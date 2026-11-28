using System.Runtime.InteropServices;

namespace G29Trainer.Native;

/// <summary>Estado do volante devolvido pelo SDK (layout igual ao DIJOYSTATE2 do DirectInput).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DIJOYSTATE2ENGINES
{
    public int lX, lY, lZ, lRx, lRy, lRz;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)] public int[] rglSlider;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public uint[] rgdwPOV;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)] public byte[] rgbButtons;
    public int lVX, lVY, lVZ, lVRx, lVRy, lVRz;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)] public int[] rglVSlider;
    public int lAX, lAY, lAZ, lARx, lARy, lARz;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)] public int[] rglASlider;
    public int lFX, lFY, lFZ, lFRx, lFRy, lFRz;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)] public int[] rglFSlider;
}

/// <summary>
/// P/Invoke mínimo para LogitechSteeringWheelEnginesWrapper.dll (Logitech Steering Wheel SDK).
/// Requer o G HUB instalado e a janela do jogo em foco.
/// </summary>
internal static class LogitechGSDK
{
    const string Dll = "LogitechSteeringWheelEnginesWrapper";
    const CallingConvention Cc = CallingConvention.Cdecl;

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiSteeringInitializeWithWindow([MarshalAs(UnmanagedType.I1)] bool ignoreXInputControllers, IntPtr hwnd);

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiUpdate();

    [DllImport(Dll, CallingConvention = Cc)]
    public static extern IntPtr LogiGetStateENGINES(int index);

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiIsConnected(int index);

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiSetOperatingRange(int index, int range);

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiPlaySpringForce(int index, int offsetPercentage, int saturationPercentage, int coefficientPercentage);

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiStopSpringForce(int index);

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiPlayConstantForce(int index, int magnitudePercentage);

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiStopConstantForce(int index);

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiPlayDamperForce(int index, int coefficientPercentage);

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiStopDamperForce(int index);

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiPlaySideCollisionForce(int index, int magnitudePercentage);

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiPlayDirtRoadEffect(int index, int magnitudePercentage);

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiStopDirtRoadEffect(int index);

    [DllImport(Dll, CallingConvention = Cc)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool LogiPlayLeds(int index, float currentRPM, float rpmFirstLedTurnsOn, float rpmRedLine);

    [DllImport(Dll, CallingConvention = Cc)]
    public static extern void LogiSteeringShutdown();

    public static DIJOYSTATE2ENGINES GetState(int index) =>
        Marshal.PtrToStructure<DIJOYSTATE2ENGINES>(LogiGetStateENGINES(index));
}
