using Microsoft.Extensions.Logging;
using System;

namespace Nager.PublicSuffix.RuleProviders
{
    /// <summary>
    /// Log messages of the rule providers<br/>
    /// The source generator of Microsoft.Extensions.Logging creates the methods, a message is only formatted if its log level is enabled.
    /// The event ids are listed in the README, do not change the id of an existing message.
    /// </summary>
    internal static partial class RuleProviderLog
    {
        [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Use data from cache")]
        public static partial void UsingCache(ILogger logger);

        [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The data of the cache cannot be used")]
        public static partial void CacheUnusable(ILogger logger);

        [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Failure on reading the cache")]
        public static partial void CacheReadFailed(ILogger logger, Exception exception);

        [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "Start downloading data from {Url}")]
        public static partial void DownloadStarted(ILogger logger, string url);

        [LoggerMessage(EventId = 5, Level = LogLevel.Error, Message = "Failure on download from {Url}")]
        public static partial void DownloadFailed(ILogger logger, string url, Exception exception);

        [LoggerMessage(EventId = 6, Level = LogLevel.Warning, Message = "Failure on download from {Url}, the expired data of the cache is used")]
        public static partial void ExpiredCacheUsed(ILogger logger, string url, Exception exception);

        [LoggerMessage(EventId = 7, Level = LogLevel.Warning, Message = "Failure on reading the expired cache")]
        public static partial void ExpiredCacheReadFailed(ILogger logger, Exception exception);

        [LoggerMessage(EventId = 8, Level = LogLevel.Warning, Message = "The data cannot be stored in the cache")]
        public static partial void CacheWriteFailed(ILogger logger, Exception exception);

        [LoggerMessage(EventId = 9, Level = LogLevel.Information, Message = "A build of the rules is running, its result is used")]
        public static partial void RunningBuildUsed(ILogger logger);
    }
}
