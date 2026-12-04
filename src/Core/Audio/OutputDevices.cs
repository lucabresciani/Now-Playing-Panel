using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace NowPlayingPanel.Core.Audio;

/// <summary>An active playback device, as the output picker lists it.</summary>
public sealed record OutputDevice(string Id, string FriendlyName, bool IsDefault)
{
    public OutputLabel Label => OutputLabel.Parse(FriendlyName);
}

/// <summary>
/// How a device reads in the panel. Windows names endpoints "Endpoint (Adapter)". When the endpoint part is a
/// generic kind ("Headphones (AirPods Pro)", "Speakers (Realtek(R) Audio)") the adapter is what people
/// recognise; when it is specific ("DELL U2720Q (NVIDIA High Definition Audio)") it is the name itself.
/// </summary>
public readonly record struct OutputLabel(string Name, string Kind, bool IsHeadphones)
{
    // English and Italian Windows endpoint names ("Cuffie", "Altoparlanti", "Uscita digitale"...).
    private static readonly string[] HeadphoneWords =
        ["headphone", "headset", "earphone", "earbud", "cuffie", "auricolar", "airpods", "buds", "hands-free", "handsfree"];

    private static readonly string[] GenericWords =
        ["speaker", "altoparlant", "cassa", "casse", "digital", "digitale", "output", "uscita", "line", "linea", "spdif", "vivavoce"];

    public static OutputLabel Parse(string? friendlyName)
    {
        var full = friendlyName?.Trim() ?? "";
        if (full.Length == 0) return new OutputLabel("No output", "", false);

        string kind = full, name = full;
        int open = full.IndexOf(" (", StringComparison.Ordinal);
        if (open > 0 && full.EndsWith(')'))
        {
            kind = full[..open].Trim();
            var adapter = full[(open + 2)..^1].Trim();
            bool generic = HeadphoneWords.Concat(GenericWords).Any(w => kind.Contains(w, StringComparison.OrdinalIgnoreCase));
            name = generic && adapter.Length > 0 ? adapter : kind;
        }
        bool headphones = HeadphoneWords.Any(w => full.Contains(w, StringComparison.OrdinalIgnoreCase));
        return new OutputLabel(name, kind, headphones);
    }
}

/// <summary>
/// Sets the Windows default playback device. There is no public API for this; every audio switcher (the Sound
/// control panel included) goes through the long-stable IPolicyConfig COM interface, as this does.
/// Call from an MTA thread.
/// </summary>
internal static class DefaultOutput
{
    public static void Set(string deviceId)
    {
        var policy = (IPolicyConfig)new PolicyConfigClient();
        try
        {
            foreach (var role in new[] { Role.Console, Role.Multimedia, Role.Communications })
                Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(deviceId, role));
        }
        finally
        {
            Marshal.ReleaseComObject(policy);
        }
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class PolicyConfigClient;

    // Vtable order matters; only SetDefaultEndpoint is called.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr format);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int useDefault, IntPtr format);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int useDefault, IntPtr defaultPeriod, IntPtr minimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr period);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, Role role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visible);
    }
}
