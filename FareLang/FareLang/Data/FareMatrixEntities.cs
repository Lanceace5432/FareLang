
using FareLang.Services;

namespace FareLang.Data
{
    public sealed class FarePublication
    {
        public int VersionId { get; set; }
        public required string PublishedBy { get; set; }
        public DateTime PublishedAtUtc { get; set; }
    }

    public class FareMatrixVersionEntity
    {
        public int Id { get; set; }
        public int VersionNumber { get; set; }
        public DateOnly EffectiveDate { get; set; }
        public FareMatrixStatus Status { get; set; }

        public string Source { get; set; } = "";
        public string ChangeNote { get; set; } = "";

        public string? CreatedBy { get; set; }
        public DateTime? CreatedAtUtc { get; set; }
        public DateTime? UpdatedAtUtc { get; set; }
        public Guid? Revision { get; set; }

        public List<FareRuleEntity> Rules { get; set; } = new();
    }

    public class FareRuleEntity
    {
        public int Id { get; set; }
        public int FareMatrixVersionEntityId { get; set; }

        public JeepneyType JeepneyType { get; set; }
        public decimal BaseFare { get; set; }
        public decimal RatePerKm { get; set; }
    }
}
