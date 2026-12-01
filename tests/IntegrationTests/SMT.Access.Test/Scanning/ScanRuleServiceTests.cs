using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SMT.Access.Data;
using SMT.Access.Repository;
using SMT.Access.Repository.Scanning;
using SMT.Access.Test.Feeder;
using SMT.Access.Unit;
using SMT.Domain;
using SMT.Domain.Scanning;
using SMT.Services.Mapping;
using SMT.Services.Scanning;
using SMT.ViewModel.Dto.ScanRuleDto;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace SMT.Access.Test.Scanning
{
    public class ScanRuleServiceTests : IDisposable
    {
        private readonly InMemoryAppDbContext _db;
        private readonly Component _resistor;
        private readonly Component _inductor;

        public ScanRuleServiceTests()
        {
            _db = new InMemoryAppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);

            _resistor = new Component
            {
                RCode = "R10744337",
                PartNumber = new List<string> { "810154649" },
                Specification = "Рез.S 02W2002FT,0402",
                IsActive = true,
            };
            _inductor = new Component
            {
                RCode = "R10744246",
                PartNumber = new List<string> { "GDHI1005CR18JTF", "850043958" },
                Specification = "Катуш. GDHICR18JTF,1005",
                IsActive = true,
            };

            _db.AddRange(_resistor, _inductor);
            _db.Add(new ScanRule { Name = "Semicolon", Priority = 10, Type = ScanRuleType.Split, Separators = "；;»", FieldIndex = 2 });
            _db.Add(new ScanRule { Name = "Disabled", Priority = 5, IsActive = false, Type = ScanRuleType.Position, Start = 1, Length = 9 });
            _db.SaveChanges();
        }

        public void Dispose()
        {
            _db.Dispose();
        }

        private ScanRuleService Service()
        {
            var mapper = new MapperConfiguration(cfg =>
            {
                cfg.AddProfile<ScanningMappingProfile>();
                cfg.AddProfile<ModelToResourceProfile>();
            }).CreateMapper();

            return new ScanRuleService(new ScanRuleRepository(_db), new UnmatchedScanRepository(_db),
                new ComponentRepository(_db), mapper, new UnitOfWork(_db, NullLogger<UnitOfWork>.Instance));
        }

        [Fact]
        public async Task Resolve_FullWidthLabel_FindsComponentByPartNumber()
        {
            var result = await Service().ResolveAsync(new ScanResolveRequest { Raw = ScanRuleEngineTests.FullWidthLabel });

            Assert.True(result.Found);
            Assert.Equal(_resistor.Id, result.Component.Id);
            Assert.Equal("810154649", result.PrintPartNumber);
            Assert.Equal("Semicolon", result.RuleName);
        }

        [Fact]
        public async Task Resolve_ScannerMangledLabel_FindsAlternatePartNumber()
        {
            var result = await Service().ResolveAsync(new ScanResolveRequest { Raw = ScanRuleEngineTests.ScannerMangledLabel + "\r\n" });

            Assert.True(result.Found);
            Assert.Equal(_inductor.Id, result.Component.Id);
            Assert.Equal("AlternatePartNumber", result.MatchedBy);
            Assert.Equal("850043958", result.PrintPartNumber);
            Assert.Empty(_db.UnmatchedScans);
        }

        [Fact]
        public async Task Resolve_BareRCode_PrintsThePrimaryPartNumber()
        {
            var result = await Service().ResolveAsync(new ScanResolveRequest { Raw = "r10744246" });

            Assert.True(result.Found);
            Assert.Null(result.RuleId);
            Assert.Equal("RCode", result.MatchedBy);
            Assert.Equal("GDHI1005CR18JTF", result.PrintPartNumber);
        }

        [Fact]
        public async Task Resolve_Unknown_IsRecordedOncePerText()
        {
            var service = Service();

            var first = await service.ResolveAsync(new ScanResolveRequest { Raw = "ZZ#999#unknown", Source = "PrinterApp" });
            await service.ResolveAsync(new ScanResolveRequest { Raw = "ZZ#999#unknown", Source = "PrinterApp" });

            Assert.False(first.Found);
            var scan = Assert.Single(_db.UnmatchedScans);
            Assert.Equal(2, scan.Count);
            Assert.Equal("PrinterApp", scan.Source);
        }

        [Fact]
        public async Task CreatingARule_ClosesUnmatchedScansItNowResolves()
        {
            var service = Service();
            await service.ResolveAsync(new ScanResolveRequest { Raw = "ZZ#810154649#2026" });
            await service.ResolveAsync(new ScanResolveRequest { Raw = "still-unknown" });

            var rule = await service.CreateAsync(new ScanRuleSave
            {
                Name = "Hash label",
                Priority = 20,
                Type = ScanRuleType.Split,
                Separators = "#",
                FieldIndex = 2,
            }, "operator1");

            Assert.Equal("operator1", rule.CreatedBy);

            var open = await service.GetUnmatchedAsync(includeClosed: false);
            Assert.Equal("still-unknown", Assert.Single(open).Raw);

            var closed = _db.UnmatchedScans.Single(u => u.Raw == "ZZ#810154649#2026");
            Assert.NotNull(closed.ResolvedAt);
            Assert.Equal(rule.Id, closed.ResolvedByRuleId);
        }

        [Fact]
        public async Task Create_InvalidRule_IsRejected()
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => Service().CreateAsync(new ScanRuleSave
            {
                Name = "Broken",
                Type = ScanRuleType.Regex,
                Pattern = "(",
            }, null));
        }

        [Fact]
        public async Task Test_DraftRule_ReportsWithoutRecording()
        {
            var response = await Service().TestAsync(new ScanTestRequest
            {
                Raw = "ZZ#810154649#2026",
                Rule = new ScanRuleSave { Type = ScanRuleType.Split, Separators = "#", FieldIndex = 2 },
            });

            Assert.Null(response.Error);
            Assert.True(response.Result.Found);
            var step = Assert.Single(response.Steps);
            Assert.Equal("810154649", step.Extracted);
            Assert.Empty(_db.UnmatchedScans);
        }

        [Fact]
        public async Task Test_WithoutDraft_ReportsEveryActiveStep()
        {
            var response = await Service().TestAsync(new ScanTestRequest { Raw = ScanRuleEngineTests.FullWidthLabel });

            // Whole text + the one active rule; the disabled rule is skipped.
            Assert.Equal(new[] { "Whole text", "Semicolon" }, response.Steps.Select(s => s.RuleName));
            Assert.True(response.Result.Found);
        }
    }
}
