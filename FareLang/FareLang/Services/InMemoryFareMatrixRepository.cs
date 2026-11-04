namespace FareLang.Services
{
    public class InMemoryFareMatrixRepository
        : IFareMatrixRepository
    {
        private readonly Dictionary<JeepneyType, FareRule>
            _rules = new()
        {
            [JeepneyType.Traditional] =
               new FareRule(14.00m, 2.00m),

            [JeepneyType.Modern] =
               new FareRule(17.00m, 2.40m)
        };

        public FareRule? GetRule(JeepneyType type)
        {
            if (_rules.TryGetValue(type, out var rule))
            {
                return rule;
            }

            return null;
        }
    }
}
