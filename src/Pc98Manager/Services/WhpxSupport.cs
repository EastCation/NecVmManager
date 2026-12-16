using System.Runtime.InteropServices;

namespace Pc98Manager.Services;

/// <summary>
/// 检测 Windows Hypervisor Platform（WHPX）是否可用。
/// 与 NP21W x64 WHPX 后端的 i386whpxfunc_is_available() 使用相同的
/// WHvGetCapability(WHvCapabilityCodeHypervisorPresent) 判断。
/// </summary>
public static class WhpxSupport
{
    private const int WhvCapabilityCodeHypervisorPresent = 0;

    [DllImport("WinHvPlatform.dll", ExactSpelling = true)]
    private static extern int WHvGetCapability(int capabilityCode, IntPtr capabilityBuffer, uint capabilityBufferSize, out uint writtenSize);

    public static bool IsAvailable()
    {
        try
        {
            var buffer = Marshal.AllocHGlobal(16);
            try
            {
                var hr = WHvGetCapability(WhvCapabilityCodeHypervisorPresent, buffer, 16, out _);
                return hr == 0 && Marshal.ReadInt32(buffer) != 0;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
        catch
        {
            return false;
        }
    }
}
