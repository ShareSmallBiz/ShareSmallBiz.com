using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Moq;
using ShareSmallBiz.Portal.Infrastructure.Extensions;

namespace ShareSmallBiz.Tests;

[TestClass]
public class ConfigurationOrderTests
{
    [TestMethod]
    public void EnvironmentVariable_OverridesAppSettings()
    {
        const string variable = "ConfigurationOrderTest__Secret";
        var folder = Directory.CreateTempSubdirectory("ssb-config-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "appsettings.json"), """{ "ConfigurationOrderTest": { "Secret": "" } }""");
            Environment.SetEnvironmentVariable(variable, "from-environment");
            var environment = new Mock<IWebHostEnvironment>();
            environment.Setup(e => e.EnvironmentName).Returns("Production");

            var builder = new ConfigurationBuilder().SetBasePath(folder);
            builder.AddCustomConfiguration(environment.Object);
            var configuration = builder.Build();

            Assert.AreEqual("from-environment", configuration["ConfigurationOrderTest:Secret"]);
            (configuration as IDisposable)?.Dispose();
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
            Directory.Delete(folder, recursive: true);
        }
    }
}
