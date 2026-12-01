using AutoMapper;
using SMT.Domain.Scanning;
using SMT.ViewModel.Dto.ScanRuleDto;

namespace SMT.Services.Mapping
{
    // Scan rule mappings, kept in their own profile like FeederMappingProfile.
    public class ScanningMappingProfile : Profile
    {
        public ScanningMappingProfile()
        {
            CreateMap<ScanRuleSave, ScanRule>()
                .ForMember(d => d.Id, o => o.Ignore())
                .ForMember(d => d.CreatedBy, o => o.Ignore())
                .ForMember(d => d.CreatedAt, o => o.Ignore())
                .ForMember(d => d.UpdatedBy, o => o.Ignore())
                .ForMember(d => d.UpdatedAt, o => o.Ignore());

            CreateMap<ScanRule, ScanRuleResponse>();

            CreateMap<UnmatchedScan, UnmatchedScanResponse>();
        }
    }
}
