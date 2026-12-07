using System;
using System.Collections.Generic;

#if NETSTANDARD2_1_OR_GREATER || NET6_0_OR_GREATER

using System.Diagnostics.CodeAnalysis;

#endif

namespace Nager.PublicSuffix.Models
{
    /// <summary>
    /// Represents a tree of Top Level Domains (TLD)
    /// </summary>
    public class DomainDataStructure
    {
        //Most nodes of the tree are leaves, the dictionary is therefore only created when it is needed
        private Dictionary<string, DomainDataStructure>? _nested;

        /// <summary>
        /// The TLD Domain
        /// </summary>
        public string Domain { get; set; }

        /// <summary>
        /// The type of TLD Domain. <see cref="TldRule"/>.
        /// </summary>
        public TldRule? TldRule { get; set; }

        /// <summary>
        /// The children of this TLD Domain
        /// </summary>
        public Dictionary<string, DomainDataStructure> Nested
        {
            get { return this._nested ??= new Dictionary<string, DomainDataStructure>(); }
            set { this._nested = value; }
        }

        /// <summary>
        /// Creates a new <see cref="DomainDataStructure"/> for <paramref name="domain"/>.
        /// </summary>
        /// <param name="domain">The Domain.</param>
        public DomainDataStructure(string domain)
        {
            this.Domain = domain;
        }

        /// <summary>
        /// Creates a new <see cref="DomainDataStructure"/> for <paramref name="domain"/>.
        /// </summary>
        /// <param name="domain">The Domain.</param>
        /// <param name="tldRule">The type of TLD domain.</param>
        public DomainDataStructure(string domain, TldRule tldRule)
        {
            this.Domain = domain;
            this.TldRule = tldRule;
        }

        /// <summary>
        /// The children of this TLD Domain, without creating the dictionary for a leaf
        /// </summary>
        internal IEnumerable<DomainDataStructure> NestedValues
        {
            get
            {
                if (this._nested == null)
                {
                    return [];
                }

                return this._nested.Values;
            }
        }

        /// <summary>
        /// Get the child for <paramref name="domain"/>, without creating the dictionary for a leaf
        /// </summary>
        internal bool TryGetNested(
            string domain,
#if NETSTANDARD2_1_OR_GREATER || NET6_0_OR_GREATER
            [NotNullWhen(true)]
#endif
            out DomainDataStructure? nested)
        {
            if (this._nested == null)
            {
                nested = null;
                return false;
            }

            return this._nested.TryGetValue(domain, out nested);
        }

        /// <summary>
        /// Get the child for the label <paramref name="length"/> characters long at <paramref name="startIndex"/> of <paramref name="name"/>,
        /// the child is created if it does not exist
        /// </summary>
        internal DomainDataStructure GetOrAddNested(
            string name,
            int startIndex,
            int length)
        {
            var nestedStructures = this.Nested;

#if NET9_0_OR_GREATER
            //Lookup via span, a string for the label is only required for a new child
            if (nestedStructures.TryGetAlternateLookup<ReadOnlySpan<char>>(out var lookup) &&
                lookup.TryGetValue(name.AsSpan(startIndex, length), out var existingStructure))
            {
                return existingStructure;
            }
#endif

            var label = length == name.Length ? name : name.Substring(startIndex, length);
            if (!nestedStructures.TryGetValue(label, out var nested))
            {
                nested = new DomainDataStructure(label);
                nestedStructures.Add(label, nested);
            }

            return nested;
        }
    }
}
