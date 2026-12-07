using Microsoft.Extensions.DependencyInjection;

// ⚠️ G16: lives in Utils/ but the namespace is Core.Helper.
namespace Core.Helper
{
    public class ServiceActivator
    {
        internal static IServiceProvider _serviceProvider;

        // Configure ServiceActivator with full serviceProvider
        public static void Configure(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        // Create a scope where use this ServiceActivator
        public static IServiceScope GetScope(IServiceProvider serviceProvider = null)
        {
            var provider = serviceProvider ?? _serviceProvider;
            return provider?.GetRequiredService<IServiceScopeFactory>().CreateScope();
        }
    }
}
