
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Z2Randomizer.RandomizerCore;

namespace Z2Randomizer.CommandLine.Models
{
    public class PlayerOptions
    {
        public bool DisableMusic { get; set; }
        public bool RandomizeMusic { get; set; }
        public bool MixCustomAndOriginalMusic { get; set; }
        public bool IncludeDiverseMusic { get; set; }
        public bool DisableUnsafeMusic { get; set; }

        public bool FastSpellCasting { get; set; }

        public bool RemapUpAToUpSelect { get; set; }

        public bool RemoveFlashingUponDeath { get; set; }

        public bool UpdatedHud { get; set; }

        public bool DisableHUDLag { get; set; }

        public string? Sprite { get; set; }

        public bool ChangeItemSprites { get; set; }

        public bool ChangeEnemySprites { get; set; }

        [JsonConverter(typeof(StringEnumConverter))]
        public NesColor TunicColor { get; set; }

        [JsonConverter(typeof(StringEnumConverter))]
        public NesColor SkinTone { get; set; }

        [JsonConverter(typeof(StringEnumConverter))]
        public NesColor TunicOutlineColor { get; set; }

        [JsonConverter(typeof(StringEnumConverter))]
        public NesColor ShieldTunicColor { get; set; }

        [JsonConverter(typeof(StringEnumConverter))]
        public BeamSprites BeamSprite { get; set; }

        [JsonConverter(typeof(StringEnumConverter))]
        public BeepThreshold BeepThreshold { get; set; }

        [JsonConverter(typeof(StringEnumConverter))]
        public BeepFrequency BeepFrequency { get; set; }
    }
}
