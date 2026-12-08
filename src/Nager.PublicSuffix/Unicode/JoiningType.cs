namespace Nager.PublicSuffix.Unicode
{
    /// <summary>
    /// The joining types that the rule for the zero width non-joiner (RFC 5892) distinguishes, the order is the order of the generated table
    /// </summary>
    internal enum JoiningType
    {
        NonJoining = 0,
        LeftJoining = 1,
        RightJoining = 2,
        DualJoining = 3,
        Transparent = 4
    }
}
