using Z2Randomizer.RandomizerCore;

namespace Z2Randomizer.Tests;

[TestClass]
public class SpritePatcherTests
{
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void SpriteOptionsFilterTilesByBankWithoutChangingThePlayer(bool items, bool enemies)
    {
        // Fill each CHR set with a single IPS run so records span all three kinds of tile.
        List<byte> patch = [.. "PATCH"u8];
        for (int offset = 0; offset < 0x1a000; offset += 0x2000)
        {
            int address = VanillaRom.ChrOffset + offset;
            patch.AddRange([(byte)(address >> 16), (byte)(address >> 8), (byte)address, 0, 0, 0x20, 0, 1]);
        }
        patch.AddRange("EOF"u8);
        var rom = new ROM(new byte[ROM.RomSize]);
        rom.UpdateSprite(new CharacterSprite("Test", patch.ToArray()), true, items, enemies);

        void Check(int offset, bool changed)
        {
            byte expected = changed ? (byte)1 : (byte)0;
            Assert.AreEqual(expected, rom.GetByte(ROM.ChrRomOffset + offset), $"CHR offset ${offset:X5}");
        }

        foreach (int bank in new[] { 0x8000, 0xa000, 0xc000, 0x12000, 0x14000, 0x16000, 0x18000 })
        {
            Check(bank + 0x08c0, items);   // Candle
            Check(bank + 0x0b40, enemies); // Bot
            Check(bank + 0x1400, enemies); // Iron Knuckle or Fokka
            Check(bank + 0x1800, true);    // Hoist tiles $81/$83
            Check(bank + 0x183f, true);
            Check(bank + 0x1ac0, true);    // Hoist tiles $ad/$af
            Check(bank + 0x1aff, true);
        }

        Check(0x3800, items);   // Heart container
        Check(0x5820, items);   // Magic container
        Check(0x3700, true);    // West/East hoist
        Check(0x7200, true);    // Town hoist
        Check(0x2d00, enemies); // West enemy
        Check(0x4d00, enemies); // East enemy
        Check(0x6d00, true);    // Town NPC
        Check(0xd0e0, enemies); // Thunderbird
        Check(0x11440, true);   // Overworld player
        Check(0x11480, enemies);
        Check(0x11740, true);   // Overworld player
    }

    [TestMethod]
    public void EnemySpritesDefaultOnAndStayIndependentOfFlags()
    {
        var config = new RandomizerConfiguration();
        Assert.IsTrue(config.ChangeEnemySprites);
        var flags = config.SerializeFlags();
        config.ChangeEnemySprites = false;
        Assert.AreEqual(flags, config.SerializeFlags());
        config.DeserializeFlags(flags);
        Assert.IsFalse(config.Export(new RandomizerCore.Primitives.Random(1234)).ChangeEnemySprites);
    }
}
