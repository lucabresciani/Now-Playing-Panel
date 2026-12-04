using CoolMediaPlayer.Core.Audio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace CoolMediaPlayer;

/// <summary>The output picker in the utility row: where the sound is going, and a menu to send it elsewhere.</summary>
public sealed partial class PanelWindow
{
    private const string GlyphSpeakers = "", GlyphHeadphones = "";

    private IReadOnlyList<OutputDevice> _outputs = [];
    private int _outputRequest;

    private void InitializeOutputPicker()
    {
        OutputMenu.Opening += (_, _) => _ = RefreshOutputMenuAsync();
        ShownChanged += shown => { if (!shown) OutputMenu.Hide(); };
        ApplyOutput(default);
    }

    /// <summary>Labels the pill with the device the volume service is bound to (the Windows default output).</summary>
    private void ApplyOutput(VolumeState v)
    {
        var label = OutputLabel.Parse(v.Available ? v.DeviceName : null);
        OutputText.Text = label.Name;
        OutputGlyph.Glyph = label.IsHeadphones ? GlyphHeadphones : GlyphSpeakers;
        var tip = v.Available && !string.IsNullOrWhiteSpace(v.DeviceName)
            ? $"Uscita audio: {v.DeviceName}. Clic per cambiarla"
            : "Nessuna uscita audio. Clic per sceglierne una";
        ToolTipService.SetToolTip(OutputButton, tip);
        AutomationProperties.SetName(OutputButton, tip);
    }

    /// <summary>Fills the menu from the last known list at once, then from a fresh one (devices come and go).</summary>
    private async Task RefreshOutputMenuAsync()
    {
        FillOutputMenu(_outputs);
        if (_volume is null) return;
        int request = ++_outputRequest;
        var fresh = await _volume.GetOutputsAsync();
        if (request != _outputRequest) return;
        _outputs = fresh;
        FillOutputMenu(fresh);
    }

    private void FillOutputMenu(IReadOnlyList<OutputDevice> outputs)
    {
        OutputMenu.Items.Clear();
        if (outputs.Count == 0)
        {
            OutputMenu.Items.Add(new MenuFlyoutItem { Text = "Nessuna uscita trovata", IsEnabled = false });
            return;
        }

        // Product names are what people recognise; two endpoints of one product (e.g. speakers and the digital
        // output of the same sound card) keep their full Windows names so they can be told apart.
        var labels = outputs.Select(o => o.Label).ToList();
        foreach (var (device, label) in outputs.Zip(labels))
        {
            bool shared = labels.Count(l => l.Name == label.Name) > 1;
            var item = new ToggleMenuFlyoutItem
            {
                Text = shared ? device.FriendlyName : label.Name,
                IsChecked = device.IsDefault,
                Icon = new FontIcon { Glyph = label.IsHeadphones ? GlyphHeadphones : GlyphSpeakers },
            };
            ToolTipService.SetToolTip(item, device.FriendlyName);
            var id = device.Id;
            item.Click += (_, _) => SelectOutput(id);
            OutputMenu.Items.Add(item);
        }
    }

    private void SelectOutput(string id)
    {
        if (_volume is null) return;
        _outputs = _outputs.Select(o => o with { IsDefault = o.Id == id }).ToList();
        // Answer at once with the chosen name; the volume service confirms (or corrects) when Windows has switched.
        if (_outputs.FirstOrDefault(o => o.Id == id) is { } chosen)
        {
            OutputText.Text = chosen.Label.Name;
            OutputGlyph.Glyph = chosen.Label.IsHeadphones ? GlyphHeadphones : GlyphSpeakers;
        }
        _volume.SetDefaultOutput(id);
    }
}
