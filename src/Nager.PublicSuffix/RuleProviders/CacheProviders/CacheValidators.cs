using System;
using System.Net.Http;
using System.Net.Http.Headers;

namespace Nager.PublicSuffix.RuleProviders.CacheProviders
{
    /// <summary>
    /// The validators of the cached data, the headers <c>ETag</c> and <c>Last-Modified</c> of the http response that delivered the data
    /// </summary>
    /// <remarks>
    /// After the cache has expired the <see cref="CachedHttpRuleProvider"/> sends them to the server (<c>If-None-Match</c>, <c>If-Modified-Since</c>),
    /// an unchanged list is not downloaded again. See <see cref="IRevalidatingCacheProvider"/>.
    /// </remarks>
    public sealed class CacheValidators : IEquatable<CacheValidators>
    {
        /// <summary>
        /// The entity tag of the data as it is written in the header <c>ETag</c>, for example <c>"0f1b48ee"</c> or <c>W/"0f1b48ee"</c>
        /// </summary>
        public string? EntityTag { get; }

        /// <summary>
        /// The time of the last change of the data, the header <c>Last-Modified</c> (in seconds, as in the header)
        /// </summary>
        public DateTimeOffset? LastModified { get; }

        /// <summary>
        /// CacheValidators
        /// </summary>
        /// <param name="entityTag">The value of the header <c>ETag</c> including the quotation marks</param>
        /// <param name="lastModified">The value of the header <c>Last-Modified</c></param>
        /// <exception cref="ArgumentException">
        /// Both values are null, or <paramref name="entityTag"/> is not a valid entity tag (for example without quotation marks).
        /// </exception>
        public CacheValidators(string? entityTag, DateTimeOffset? lastModified)
        {
            if (entityTag == null && lastModified == null)
            {
                throw new ArgumentException("An entity tag or the time of the last change is required");
            }

            //The value is sent to the server again, a line break or a missing quotation mark must not get into the request
            if (entityTag != null && !IsValidEntityTag(entityTag))
            {
                throw new ArgumentException("The value is not a valid entity tag", nameof(entityTag));
            }

            this.EntityTag = entityTag;

            //An http date has no fractions of a second, the value is the same after it is stored as text
            if (lastModified.HasValue)
            {
                var utcTicks = lastModified.Value.UtcTicks;
                this.LastModified = new DateTimeOffset(utcTicks - (utcTicks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
            }
        }

        /// <summary>
        /// Checks the value of an <c>ETag</c> header
        /// </summary>
        internal static bool IsValidEntityTag(string entityTag)
        {
            return EntityTagHeaderValue.TryParse(entityTag, out var parsedEntityTag) && parsedEntityTag.ToString() == entityTag;
        }

        /// <summary>
        /// The validators of a response
        /// </summary>
        /// <returns>null if the response has neither <c>ETag</c> nor <c>Last-Modified</c></returns>
        internal static CacheValidators? FromResponse(HttpResponseMessage response)
        {
            var entityTag = response.Headers.ETag?.ToString();
            var lastModified = response.Content?.Headers.LastModified;

            if (entityTag == null && lastModified == null)
            {
                return null;
            }

            return new CacheValidators(entityTag, lastModified);
        }

        /// <summary>
        /// Adds the headers <c>If-None-Match</c> and <c>If-Modified-Since</c> to the request
        /// </summary>
        internal void AddTo(HttpRequestMessage request)
        {
            if (this.EntityTag != null)
            {
                request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Parse(this.EntityTag));
            }

            if (this.LastModified.HasValue)
            {
                request.Headers.IfModifiedSince = this.LastModified;
            }
        }

        /// <inheritdoc />
        public bool Equals(CacheValidators? other)
        {
            if (other is null)
            {
                return false;
            }

            return string.Equals(this.EntityTag, other.EntityTag, StringComparison.Ordinal) && this.LastModified == other.LastModified;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            return this.Equals(obj as CacheValidators);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            var hashCode = this.EntityTag == null ? 0 : StringComparer.Ordinal.GetHashCode(this.EntityTag);

            return (hashCode * 397) ^ this.LastModified.GetHashCode();
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return $"ETag: {this.EntityTag}, Last-Modified: {this.LastModified:R}";
        }
    }
}
