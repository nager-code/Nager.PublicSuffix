namespace Nager.PublicSuffix.Unicode
{
    /// <summary>
    /// The bidi classes that the bidi rule of IDNA (RFC 5893) distinguishes, the order is the order of the generated table
    /// </summary>
    internal enum BidiClass
    {
        /// <summary>A class that is not allowed in a label of a domain with a right-to-left label</summary>
        Other = 0,
        LeftToRight = 1,
        RightToLeft = 2,
        ArabicLetter = 3,
        ArabicNumber = 4,
        EuropeanNumber = 5,
        EuropeanSeparator = 6,
        CommonSeparator = 7,
        EuropeanTerminator = 8,
        OtherNeutral = 9,
        BoundaryNeutral = 10,
        NonspacingMark = 11
    }
}
