using System.Text.RegularExpressions;
using Z2Randomizer.RandomizerCore;

namespace Z2Randomizer.Tests;

[TestClass]
public class HintsTests
{
    //10 is the max that formats well. 11 "works" but runs into the padding. 12+ Overflows off the text box.
    //TODO: This test is probably broken with the new non-spell wizards. Fix it eventually
    const int MAX_HINT_LENGTH = 11;
    [TestMethod]
    public void EnsureAllHintsAreValid()
    {
        List<string> hints = CustomTexts.GENERIC_WIZARD_TEXTS
            .Union(CustomTexts.RIVER_MAN_TEXTS).ToList()
            .Union(CustomTexts.BAGU_TEXTS).ToList();

        CustomTexts.WIZARD_SPELL_TEXTS_BY_COLLECTABLE.Values.SelectMany(i => i).ToList().ForEach(hints.Add);
        CustomTexts.WIZARD_SPELL_TEXTS_BY_TOWN.Values.SelectMany(i => i).ToList().ForEach(hints.Add);

        foreach (string hint in hints)
        {
            Assert.IsTrue(Regex.IsMatch(hint.ToUpper(), @"^[-A-Z0-9 /,.!?*\n$]+$"), "Hint contains an invalid character: " + hint);
            string[] parts = hint.Split('$');
            Assert.IsFalse(parts.Any(i => i.Length > MAX_HINT_LENGTH), "Hint has a part that is too long: " + hint);
        }
    }

    [TestMethod]
    public void CustomDialogFitsInTheTextBox()
    {
        string[] dialogs = [
            .. CustomTexts.GENERIC_WIZARD_TEXTS,
            .. CustomTexts.RIVER_MAN_TEXTS,
            .. CustomTexts.BAGU_TEXTS,
            .. CustomTexts.DOWNSTAB_TEXTS,
            .. CustomTexts.UPSTAB_TEXTS,
            .. CustomTexts.KNOW_NOTHING_TEXTS,
            .. CustomTexts.MARIO_KNOW_NOTHING_TEXTS,
            .. CustomTexts.KNOW_NOTHING_OUTSIDE_TEXTS,
            .. CustomTexts.KNOW_NOTHING_KID_TEXTS,
            .. CustomTexts.KNOW_NOTHING_SARIA_GREETER_TEXTS,
            .. CustomTexts.MOVING_NPC_TEXTS,
            .. CustomTexts.ALREADY_HAVE_ITEM_TEXTS,
            .. CustomTexts.NOT_ENOUGH_CONTAINERS_TEXTS,
            .. CustomTexts.COMMUNITY_NONSPELL_GET_TEXT,
            .. CustomTexts.WIZARD_SPELL_TEXTS_BY_TOWN.Values.SelectMany(texts => texts),
            .. CustomTexts.WIZARD_SPELL_TEXTS_BY_COLLECTABLE.Values.SelectMany(texts => texts),
        ];

        foreach (string dialog in dialogs)
        {
            Assert.IsTrue(new Text(dialog).ValidateDialogText(), $"Dialog \"{dialog}\" exceeds the text box limit of 6 lines with 11 characters per line.");
        }
    }
}
