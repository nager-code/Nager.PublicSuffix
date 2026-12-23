using Microsoft.Extensions.Logging;
using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders
{
    /// <summary>
    /// Runs one build of the rules of a http rule provider at a time, a call during a running build uses its result
    /// </summary>
    /// <remarks>
    /// A call that starts while a build is running does not start a second download. It waits for the running build and gets its result:
    /// it returns when the build has loaded the rules and it throws the exception of the build if the build fails,
    /// the waiting calls of a failing download do not download one after another.
    /// A waiting call runs its own build after the running build if it requires new data and the running build may use a cache,
    /// or if the running build was canceled by its caller.
    /// </remarks>
    internal sealed class BuildCoordinator
    {
        private readonly object _lock = new();
        private RunningBuild? _runningBuild;

        /// <summary>
        /// Runs <paramref name="build"/> or waits for the running build and uses its result
        /// </summary>
        /// <param name="build">Loads the rules with the token of the caller</param>
        /// <param name="loadsNewData">
        /// True if <paramref name="build"/> downloads the list in any case and does not use a cache.
        /// Such a call does not use the result of a running build that may use a cache, it runs its own build afterwards.
        /// </param>
        /// <param name="logger">The logger of the rule provider</param>
        /// <param name="cancellationToken">The token of the caller, it ends the wait for a running build without canceling the running build</param>
        public async Task RunAsync(
            Func<Task> build,
            bool loadsNewData,
            ILogger logger,
            CancellationToken cancellationToken)
        {
            while (true)
            {
                RunningBuild? runningBuild;
                RunningBuild? ownBuild = null;

                lock (this._lock)
                {
                    runningBuild = this._runningBuild;
                    if (runningBuild is null)
                    {
                        ownBuild = new RunningBuild(loadsNewData);
                        this._runningBuild = ownBuild;
                    }
                }

                if (ownBuild is not null)
                {
                    await this.RunOwnBuildAsync(ownBuild, build, cancellationToken).ConfigureAwait(false);
                    return;
                }

                var usesResult = !loadsNewData || runningBuild!.LoadsNewData;
                if (usesResult)
                {
                    RuleProviderLog.RunningBuildUsed(logger);
                }

                var failure = await WaitAsync(runningBuild!.Completion, cancellationToken).ConfigureAwait(false);

                //The cancellation of the running call is not a result of the build, this call or another waiting call starts the next build
                if (!usesResult || runningBuild.IsCanceledByCaller)
                {
                    continue;
                }

                failure?.Throw();

                return;
            }
        }

        private async Task RunOwnBuildAsync(
            RunningBuild ownBuild,
            Func<Task> build,
            CancellationToken cancellationToken)
        {
            ExceptionDispatchInfo? failure = null;

            try
            {
                await build().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
                throw;
            }
            finally
            {
                //A call that starts after this point runs its own build
                lock (this._lock)
                {
                    this._runningBuild = null;
                }

                var isCanceledByCaller = failure?.SourceException is OperationCanceledException && cancellationToken.IsCancellationRequested;
                ownBuild.Complete(failure, isCanceledByCaller);
            }
        }

        /// <summary>
        /// Waits for the running build, the token of the waiting call does not cancel the running build
        /// </summary>
        /// <returns>The failure of the running build, <c>null</c> if it has loaded the rules</returns>
        private static async Task<ExceptionDispatchInfo?> WaitAsync(
            Task<ExceptionDispatchInfo?> completion,
            CancellationToken cancellationToken)
        {
            if (completion.IsCompleted || !cancellationToken.CanBeCanceled)
            {
                return await completion.ConfigureAwait(false);
            }

            var cancellation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (cancellationToken.Register(state => ((TaskCompletionSource<bool>)state!).TrySetResult(true), cancellation))
            {
                if (await Task.WhenAny(completion, cancellation.Task).ConfigureAwait(false) != completion)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
            }

            return await completion.ConfigureAwait(false);
        }

        private sealed class RunningBuild
        {
            private readonly TaskCompletionSource<ExceptionDispatchInfo?> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public RunningBuild(bool loadsNewData)
            {
                this.LoadsNewData = loadsNewData;
            }

            /// <summary>
            /// The build downloads the list in any case, it does not use a cache
            /// </summary>
            public bool LoadsNewData { get; }

            /// <summary>
            /// The build was canceled by its caller, it has no result for a waiting call
            /// </summary>
            /// <remarks>Set before <see cref="Completion"/> is completed</remarks>
            public bool IsCanceledByCaller { get; private set; }

            /// <summary>
            /// Completed with the failure of the build, <c>null</c> if the build has loaded the rules
            /// </summary>
            public Task<ExceptionDispatchInfo?> Completion => this._completion.Task;

            public void Complete(
                ExceptionDispatchInfo? failure,
                bool isCanceledByCaller)
            {
                this.IsCanceledByCaller = isCanceledByCaller;
                this._completion.TrySetResult(failure);
            }
        }
    }
}
