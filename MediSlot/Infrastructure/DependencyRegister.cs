using AutoMapper;
using Core.Utils;
using Repository.IRepository;
using Repository.Repository;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Service.IServices;
using Service.Notifications;
using Service.Services;
using UnitofWork;

namespace MediSlot.Infrastructure
{
    public class DependencyRegister
    {
        public DependencyRegister(WebApplicationBuilder applicationBuilder)
        {
            ConfigurationManager configuration = applicationBuilder.Configuration;
            IServiceCollection services = applicationBuilder.Services;
            Config.config = configuration;
            if (applicationBuilder.Environment.IsDevelopment())
                Config.env = Environments.Development;
            else
                Config.env = Environments.Production;
            Config.url = configuration.GetSection("SiteUrl").Value!;

            #region Auto_Mapper
            // ⚠️ G22: the singleton below holds all maps; AddAutoMapper finds no Profiles (TryAdd keeps the singleton).
            IMapper mapper = MappingRegister.RegisterMaps().CreateMapper();
            services.AddSingleton(mapper);
            services.AddAutoMapper(AppDomain.CurrentDomain.GetAssemblies());
            #endregion

            #region ErrorHandling
            services.AddProblemDetails();
            services.AddRouting(options => options.LowercaseUrls = true);
            #endregion

            #region Logs
            var levelSwitch = new LoggingLevelSwitch();
            levelSwitch.MinimumLevel = LogEventLevel.Information;
            services.AddLogging(builder =>
            {
                builder.AddConfiguration(configuration.GetSection("Serilog"))
                  .AddSerilog(new LoggerConfiguration().MinimumLevel.ControlledBy(levelSwitch).WriteTo.File($"logs\\logs-{DateTime.Now.ToString("D")}.log").CreateLogger())
                  .AddConsole();
                builder.AddDebug();
            });
            #endregion

            #region Jobs
            // services.AddHostedService<MyBackgroundWorker>();
            #endregion

            #region Repository
            // G1: registering a repo here is optional — services reach repositories only via IUnitOfWork.
            services.AddScoped<IPatientRepository, PatientRepository>();
            services.AddScoped<IDoctorRepository, DoctorRepository>();
            services.AddScoped<ISpecializationRepository, SpecializationRepository>();
            // services.AddScoped<I{Entity}Repository, {Entity}Repository>();
            #endregion

            #region Services
            // G2: no assembly scanning — every service must be registered here.
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.AddSession();
            services.AddScoped<ResultModel>();
            services.AddScoped<ISeedService, SeedService>();
            services.AddScoped<IPatientService, PatientService>();
            services.AddScoped<IDemoDataSeeder, DemoDataSeeder>();
            services.AddScoped<IDoctorService, DoctorService>();
            services.AddScoped<ISpecializationService, SpecializationService>();
            services.AddScoped<IStaffService, StaffService>();
            services.AddScoped<IScheduleService, ScheduleService>();
            services.AddScoped<IAppointmentService, AppointmentService>();
            services.AddScoped<IBillingService, BillingService>();
            // OBSERVER: patients, doctors and the console log subscribe to appointment events.
            services.AddSingleton<PatientNotifier>();
            services.AddSingleton<DoctorNotifier>();
            services.AddSingleton<ConsoleLogNotifier>();
            services.AddScoped<IAppointmentEventPublisher>(sp =>
            {
                var publisher = new AppointmentEventPublisher(sp.GetRequiredService<IUnitOfWork>(), sp.GetRequiredService<ILogger<AppointmentEventPublisher>>());
                publisher.Subscribe(sp.GetRequiredService<PatientNotifier>());
                publisher.Subscribe(sp.GetRequiredService<DoctorNotifier>());
                publisher.Subscribe(sp.GetRequiredService<ConsoleLogNotifier>());
                return publisher;
            });
            services.AddScoped<INotificationService, NotificationService>();
            services.AddScoped<IPortalService, PortalService>();
            services.AddHostedService<ReminderWorker>();
            // services.AddScoped<I{Feature}Service, {Feature}Service>();
            #endregion
        }
    }
}
