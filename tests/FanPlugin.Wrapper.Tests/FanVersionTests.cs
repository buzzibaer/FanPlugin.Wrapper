using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FanPlugin.Wrapper.Tests
{
    [TestClass]
    public class FanVersionTests
    {
        [TestMethod]
        public void AssemblyAndFileVersions_Are0510()
        {
            var assembly = typeof(Fan).Assembly;
            Assert.AreEqual("0.5.1.0", assembly.GetName().Version.ToString());
            var fileVersion = (System.Reflection.AssemblyFileVersionAttribute)
                System.Attribute.GetCustomAttribute(assembly, typeof(System.Reflection.AssemblyFileVersionAttribute));
            Assert.AreEqual("0.5.1.0", fileVersion.Version);
        }
    }
}
