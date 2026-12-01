using SMT.Domain.Scanning;
using SMT.Services.Scanning;
using Xunit;

namespace SMT.Access.Test.Scanning
{
    public class ScanRuleEngineTests
    {
        // Real scans from the store (PrinterApp scan.log, 2026-12-01).
        public const string FullWidthLabel =
            "AA01344657A00010017；810154649；RE-贴片玻璃釉膜电阻RC-02W2002FT$0402WGF2002TCE$WR04X2002FTL；2026-10-06；69572；10000；2026-10-06";

        // The same kind of label as typed by the keyboard-wedge scanner: '；' arrives as '»'.
        public const string ScannerMangledLabel =
            "AA01345988A00010003»850043958»R-Ì¨çÐGDHI1005CR18JTF$SDCL1005CR18JTDF$­»2026-04-25»45948»10000»DGACR60102KHB";

        private static ScanRule Semicolon() => new ScanRule
        {
            Name = "Semicolon",
            Type = ScanRuleType.Split,
            Separators = "；;»",
            FieldIndex = 2,
        };

        [Fact]
        public void Split_TakesSecondField_FromFullWidthLabel()
        {
            Assert.Equal("810154649", ScanRuleEngine.Extract(Semicolon(), FullWidthLabel));
        }

        [Fact]
        public void Split_TakesSecondField_FromScannerMangledLabel()
        {
            Assert.Equal("850043958", ScanRuleEngine.Extract(Semicolon(), ScannerMangledLabel));
        }

        [Fact]
        public void Split_WithoutSeparatorInText_DoesNotApply()
        {
            Assert.Null(ScanRuleEngine.Extract(Semicolon(), "AA01345988A00010003"));
        }

        [Fact]
        public void Split_FieldOutOfRange_DoesNotApply()
        {
            var rule = Semicolon();
            rule.FieldIndex = 9;

            Assert.Null(ScanRuleEngine.Extract(rule, "a;b;c"));
        }

        [Fact]
        public void Split_RemoveEmptyFields_TreatsRepeatedSpacesAsOne()
        {
            var rule = new ScanRule { Type = ScanRuleType.Split, Separators = " ", FieldIndex = 2, RemoveEmptyFields = true };

            Assert.Equal("CL05-100N", ScanRuleEngine.Extract(rule, "HKC   CL05-100N  5000"));
        }

        [Fact]
        public void RemoveChars_AreStrippedFromTheCode()
        {
            var rule = new ScanRule { Type = ScanRuleType.Split, Separators = "&", FieldIndex = 2, RemoveChars = "_" };

            Assert.Equal("RC040210K", ScanRuleEngine.Extract(rule, "X&RC0402_10K&Y"));
        }

        [Fact]
        public void Position_TakesFixedSlice()
        {
            var rule = new ScanRule { Type = ScanRuleType.Position, Start = 1, Length = 11 };

            Assert.Equal("1203-001234", ScanRuleEngine.Extract(rule, "1203-001234S5000LOT99"));
            Assert.Null(ScanRuleEngine.Extract(rule, "SHORT"));
        }

        [Fact]
        public void Regex_UsesNamedCodeGroup()
        {
            var rule = new ScanRule
            {
                Type = ScanRuleType.Regex,
                Pattern = "^(?=.{31}$)(?=.*---).{5}(?<code>.{9})",
            };

            Assert.Equal("123456789", ScanRuleEngine.Extract(rule, "AB---123456789XXXXXXXXXXXXXXXXX"));
            Assert.Null(ScanRuleEngine.Extract(rule, "AB---123456789"));
        }

        [Fact]
        public void MustContain_LimitsTheRule()
        {
            var rule = Semicolon();
            rule.MustContain = "AA0";

            Assert.Equal("850043958", ScanRuleEngine.Extract(rule, ScannerMangledLabel));
            Assert.Null(ScanRuleEngine.Extract(rule, "ZZ;850043958;x"));
        }

        [Fact]
        public void Validate_RejectsBrokenRegexAndMissingFields()
        {
            Assert.NotNull(ScanRuleEngine.Validate(new ScanRule { Name = "x", Type = ScanRuleType.Regex, Pattern = "(" }));
            Assert.NotNull(ScanRuleEngine.Validate(new ScanRule { Name = "x", Type = ScanRuleType.Split, Separators = ";" }));
            Assert.NotNull(ScanRuleEngine.Validate(new ScanRule { Name = " ", Type = ScanRuleType.Split, Separators = ";", FieldIndex = 1 }));
            Assert.Null(ScanRuleEngine.Validate(Semicolon()));
        }
    }
}
