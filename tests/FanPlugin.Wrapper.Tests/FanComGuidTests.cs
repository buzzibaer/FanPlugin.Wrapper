using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FanPlugin.Wrapper.Tests
{
    [TestClass]
    public class FanComGuidTests
    {
        [TestMethod]
        public void ReleasedComGuidsRemainStable()
        {
            AssertGuid(typeof(Fan), "1560050c-9f88-3b4d-83ab-ee7fac94a368");
            AssertGuid(typeof(FanV3), "0bd4add6-5633-33b8-bfd8-b66cd3f2ea1a");
            AssertGuid(typeof(Fan20320), "4c7c255c-a641-3586-b9d4-227bf57f1583");
            AssertGuid(typeof(FanHttp), "915a8650-dfcd-3c57-91ca-c83e69ea1b92");
            AssertGuid(typeof(Fan.SharedData), "363ee5c4-eb43-3edf-964e-be3f8bfe8e77");
            AssertGuid(typeof(FanV3.SharedData), "233d4426-213a-3c02-9583-d1cf96d8a3e2");
        }

        private static void AssertGuid(Type type, string expected)
        {
            GuidAttribute attribute = (GuidAttribute)Attribute.GetCustomAttribute(type, typeof(GuidAttribute));
            Assert.IsNotNull(attribute, type.FullName + " must have an explicit COM GUID.");
            Assert.AreEqual(expected, attribute.Value, type.FullName);
        }
    }
}
