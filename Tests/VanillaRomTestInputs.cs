using System.Reflection;
using System.Text.Json;
using CrossPlatformUI.Presets;
using Z2Randomizer.RandomizerCore;
using ConfigurationJson = global::CrossPlatformUI.SerializationContext;

namespace Z2Randomizer.Tests;

/// <summary>Setup for tests requiring a real vanilla Zelda II ROM; see README.md.</summary>
internal static class VanillaRomTestInputs
{
    internal static RandomizerConfiguration ClonePreset(string name)
    {
        var preset = name switch
        {
            nameof(StandardPreset) => StandardPreset.Preset,
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown vanilla ROM test preset")
        };
        // Clone named properties using the same JSON contract as saved UI presets.
        // Never mutate the shared preset or deserialize persisted development flags.
        var context = ConfigurationJson.Default.RandomizerConfiguration;
        return JsonSerializer.Deserialize(JsonSerializer.Serialize(preset, context), context)
            ?? throw new InvalidOperationException("Could not clone corpus preset: " + name);
    }

    internal static byte[] ReadBaseRom()
    {
        const string defaultRomPath = @"C:\emu\NES\roms\Zelda2.nes";
        var overridePath = Environment.GetEnvironmentVariable("Z2R_TEST_ROM");
        var path = string.IsNullOrWhiteSpace(overridePath) ? defaultRomPath : overridePath;
        if (!File.Exists(path))
        {
            Assert.Inconclusive($"Vanilla ROM not found at '{path}'. Set Z2R_TEST_ROM to use another path.");
        }
        var data = File.ReadAllBytes(path);
        ROM.ValidateVanillaRom(ref data);
        return data;
    }

    internal static ROM PrepareRom(RandomizerProperties props, byte[] vanilla)
    {
        var rom = new ROM(vanilla, true);
        // Match the ROM prerequisites before ProcessOverworld; these tests
        // deliberately do not simulate palace/drop RNG consumption.
        rom.WriteKasutoJarAmount(props.NewKasutoBasementRequirement);
        rom.DoHackyFixes();
        rom.AdjustGpProjectileDamage();
        rom.DisableTurningPalacesToStone();
        rom.UpdateMapPointers();
        // Invoke production preparation instead of duplicating its byte edits.
        var preparation = new Hyrule((_, _) => throw new NotSupportedException(), null!, null) { ROMData = rom };
        typeof(Hyrule).GetMethod("ShortenWizards", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(preparation, null);
        return rom;
    }
}
