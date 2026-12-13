namespace FareLang.Services
{
    public sealed class FareMatrixUnavailableException : InvalidOperationException
    {
        public FareMatrixUnavailableException()
            : base("No published fare matrix is currently in effect.")
        {
        }
    }

    public sealed class InvalidFareRuleException : InvalidOperationException
    {
        public InvalidFareRuleException()
            : base("The fare rule is missing or has an invalid base fare or rate per kilometer.")
        {
        }

        internal InvalidFareRuleException(OverflowException innerException)
            : base("The fare rule produces a fare too large to calculate.", innerException)
        {
        }
    }
}
