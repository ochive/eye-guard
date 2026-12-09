using System.Runtime.InteropServices;
using System.Text;

namespace EyeGuard.Core.AutoStart
{
    /// <summary>
    /// 根据当前进程是否运行在 MSIX 包内，选择对应的开机启动实现。
    /// </summary>
    public static class AutoStartProviderFactory
    {
        private const int AppModelErrorNoPackage = 15700;

        public static IAutoStartProvider Create()
        {
            return IsRunningInPackage()
                ? new PackagedStartupTaskProvider()
                : new RegistryAutoStartProvider();
        }

        private static bool IsRunningInPackage()
        {
            uint length = 0;
            var result = GetCurrentPackageFullName(ref length, packageFullName: null);
            return result != AppModelErrorNoPackage;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetCurrentPackageFullName(
            ref uint packageFullNameLength,
            StringBuilder? packageFullName);
    }
}
