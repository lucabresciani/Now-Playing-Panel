using CoolMediaPlayer.Core.Audio;
using Xunit.Abstractions;

public class OutputDevicesTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("Headphones (AirPods Pro)", "AirPods Pro", "Headphones", true)]
    [InlineData("Speakers (Realtek(R) Audio)", "Realtek(R) Audio", "Speakers", false)]
    [InlineData("Altoparlanti (Realtek(R) Audio)", "Realtek(R) Audio", "Altoparlanti", false)]
    [InlineData("Cuffie (WH-1000XM4)", "WH-1000XM4", "Cuffie", true)]
    [InlineData("Headset Earphone (Jabra)", "Jabra", "Headset Earphone", true)]
    [InlineData("DELL U2720Q (NVIDIA High Definition Audio)", "DELL U2720Q", "DELL U2720Q", false)]
    [InlineData("Digital Output (Realtek(R) Audio)", "Realtek(R) Audio", "Digital Output", false)]
    [InlineData("Digital Audio", "Digital Audio", "Digital Audio", false)]
    public void Splits_kind_and_product(string friendly, string name, string kind, bool headphones)
    {
        Assert.Equal(new OutputLabel(name, kind, headphones), OutputLabel.Parse(friendly));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void No_device_reads_as_no_output(string? friendly)
    {
        Assert.Equal("Nessuna uscita", OutputLabel.Parse(friendly).Name);
    }

    /// <summary>Read-only: lists the devices, never sets the default.</summary>
    [Fact]
    public async Task Lists_active_outputs_with_exactly_one_default()
    {
        using var service = new VolumeService();
        service.Start();
        if (!service.State.Available) return; // no audio device on this machine

        var outputs = await service.GetOutputsAsync();
        foreach (var o in outputs) output.WriteLine($"{(o.IsDefault ? "*" : " ")} {o.Label.Name}  [{o.FriendlyName}]");
        Assert.NotEmpty(outputs);
        Assert.Single(outputs, o => o.IsDefault);
        Assert.Equal(service.State.DeviceName, outputs.Single(o => o.IsDefault).FriendlyName);
    }
}
