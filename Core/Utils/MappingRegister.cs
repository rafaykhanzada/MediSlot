using AutoMapper;
using Core.Data.DTO;
using Core.Data.Entities;

namespace Core.Utils
{
    // ⚠️ G22: this singleton holds every map — Profile classes are not used.
    public class MappingRegister
    {
        public static MapperConfiguration RegisterMaps()
        {
            var mappingConfig = new MapperConfiguration(config =>
            {
                // config.CreateMap<Role, RoleVM>().ReverseMap();
                // config.CreateMap<User, UserVM>().ReverseMap();
                config.CreateMap<Patient, PatientVM>().ReverseMap();
                // config.CreateMap<{Entity}, {Entity}VM>().ReverseMap();
            });
            return mappingConfig;
        }
    }
}
