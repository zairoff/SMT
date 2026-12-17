using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SMT.Access.Data;
using SMT.Access.Repository.ReturnedProducts;
using SMT.Access.Test.Feeder;
using SMT.Access.Unit;
using SMT.Domain.ReturnedProducts;
using SMT.Services.Exceptions;
using SMT.Services.Mapping;
using SMT.Services.ReturnedProducts;
using SMT.ViewModel.Dto.ReturnedProductScanDto;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace SMT.Access.Test.ReturnedProducts
{
    public class ReturnedProductScanServiceTests : IDisposable
    {
        private readonly InMemoryAppDbContext _db;

        public ReturnedProductScanServiceTests()
        {
            _db = new InMemoryAppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
        }

        public void Dispose()
        {
            _db.Dispose();
        }

        private ReturnedProductScanService Service()
        {
            var mapper = new MapperConfiguration(cfg =>
            {
                cfg.AddProfile<ModelToResourceProfile>();
                cfg.AddProfile<ResourceToModelProfile>();
            }).CreateMapper();

            return new ReturnedProductScanService(mapper, new UnitOfWork(_db, NullLogger<UnitOfWork>.Instance),
                new ReturnedProductScanRepository(_db));
        }

        private static ReturnedProductScanCreate Scan(string barcode,
            ReturnedProductTransactionType type = ReturnedProductTransactionType.ExportFromRepairToStore) =>
            new ReturnedProductScanCreate
            {
                Barcode = barcode,
                SapCode = "SSBSMT55/30",
                SerialCode = "3AGNE",
                Count = 1,
                TransactionType = type,
            };

        [Fact]
        public async Task Add_SameBoardTwice_RejectsTheSecondScan()
        {
            var service = Service();
            await service.AddAsync(Scan("3AGNEY8Y000279"));

            var ex = await Assert.ThrowsAsync<ConflictException>(() => service.AddAsync(Scan("3AGNEY8Y000279")));

            Assert.Contains("3AGNEY8Y000279", ex.Message);
            Assert.Single(_db.ReturnedProductScans);
        }

        [Fact]
        public async Task Add_SameBoardWithStrayWhitespace_IsStillADuplicate()
        {
            var service = Service();
            var first = await service.AddAsync(Scan(" 3AGNEY8Y000279\r\n"));

            await Assert.ThrowsAsync<ConflictException>(() => service.AddAsync(Scan("3AGNEY8Y000279")));
            Assert.Equal("3AGNEY8Y000279", first.Barcode);
        }

        [Fact]
        public async Task Add_BoardAlreadyOnTheOtherDestinationsList_IsRejected()
        {
            var service = Service();
            await service.AddAsync(Scan("3AGNEY8Y000279", ReturnedProductTransactionType.ExportFromRepairToStore));

            await Assert.ThrowsAsync<ConflictException>(() =>
                service.AddAsync(Scan("3AGNEY8Y000279", ReturnedProductTransactionType.ExportFromRepairToUtilize)));
        }

        [Fact]
        public async Task Add_DifferentBoards_AreAllKept()
        {
            var service = Service();
            await service.AddAsync(Scan("3AGNEY8Y000279"));
            await service.AddAsync(Scan("3AGNEL61000881"));

            var list = await service.GetByTransactionTypeAsync(ReturnedProductTransactionType.ExportFromRepairToStore);

            Assert.Equal(new[] { "3AGNEY8Y000279", "3AGNEL61000881" }, list.Select(s => s.Barcode));
        }

        [Fact]
        public async Task Add_BoardAgainAfterItWasExported_IsAccepted()
        {
            // Exporting claims (removes) the scans, so a board that comes back to repair
            // later can be scanned out again.
            var service = Service();
            var scan = await service.AddAsync(Scan("3AGNEY8Y000279"));
            await service.ClaimAsync(new ReturnedProductScanClaim
            {
                TransactionType = ReturnedProductTransactionType.ExportFromRepairToStore,
                Ids = new[] { scan.Id },
            });

            await service.AddAsync(Scan("3AGNEY8Y000279"));

            Assert.Single(_db.ReturnedProductScans);
        }

        [Fact]
        public async Task Add_EmptyBarcode_IsRejected()
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => Service().AddAsync(Scan("  ")));
        }
    }
}
