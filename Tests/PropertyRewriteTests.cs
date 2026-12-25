using System.Reflection;
using Z2Randomizer.RandomizerCore;
using Random = Z2Randomizer.RandomizerCore.Primitives.Random;

namespace Z2Randomizer.Tests;

[TestClass]
public class PropertyRewriteTests
{
    [TestMethod]
    [DataRow(nameof(RandomizerProperties.IncludeSpellsInShuffle), false)]
    [DataRow(nameof(RandomizerProperties.StartHearts), 0)]
    [DataRow(nameof(RandomizerProperties.Seed), null)]
    public void ReassignmentRequiresAnExplicitScopeEvenForTheSameValue(string name, object? value)
    {
        var props = new RandomizerProperties();
        var property = typeof(RandomizerProperties).GetProperty(name)!;
        property.SetValue(props, value);
#if DEBUG
        var exception = Assert.Throws<TargetInvocationException>(() => property.SetValue(props, value));
        Assert.IsInstanceOfType<InvalidOperationException>(exception.InnerException);
        StringAssert.Contains(exception.InnerException.Message, $"RandomizerProperties.{name}");
#endif
        using (props.AllowRewrites())
        {
            property.SetValue(props, value);
        }
        Assert.AreEqual(value, property.GetValue(props));
#if DEBUG
        Assert.Throws<TargetInvocationException>(() => property.SetValue(props, value));
#endif
    }

    [TestMethod]
    public void RejectedWritesKeepTheOriginalValue()
    {
        var props = new RandomizerProperties { StartHearts = 4 };
#if DEBUG
        Assert.Throws<InvalidOperationException>(() => props.StartHearts = 8);
        Assert.AreEqual(4, props.StartHearts);
#else
        props.StartHearts = 8;
        Assert.AreEqual(8, props.StartHearts);
#endif
    }

    [TestMethod]
    public void NestedScopesKeepTheOuterPermissionUntilItIsDisposed()
    {
        var props = new RandomizerProperties { StartHearts = 4 };
        using (props.AllowRewrites())
        {
            props.StartHearts = 5;
            using (props.AllowRewrites())
            {
                props.StartHearts = 6;
            }
            props.StartHearts = 7;
        }
        Assert.AreEqual(7, props.StartHearts);
        AssertProtected(props);
    }

    [TestMethod]
    public void ExceptionExitRestoresProtection()
    {
        var props = new RandomizerProperties { StartHearts = 4 };
        Assert.Throws<ApplicationException>(() =>
        {
            using (props.AllowRewrites())
            {
                props.StartHearts = 5;
                throw new ApplicationException("Exit the rewrite scope");
            }
        });
        Assert.AreEqual(5, props.StartHearts);
        AssertProtected(props);
    }

    [TestMethod]
    public void DisposingAScopeTwiceDoesNotCloseAnotherScope()
    {
        var props = new RandomizerProperties { StartHearts = 4 };
        using (props.AllowRewrites())
        {
            var inner = props.AllowRewrites();
            inner.Dispose();
            inner.Dispose();
            props.StartHearts = 5;
        }
        AssertProtected(props);
    }

    [TestMethod]
    public void RewritePermissionBelongsToOneInstance()
    {
        var props = new RandomizerProperties { StartHearts = 4 };
        var other = new RandomizerProperties { StartHearts = 3 };
        using (props.AllowRewrites())
        {
            props.StartHearts = 5;
            AssertProtected(other);
        }
        AssertProtected(props);
    }

    [TestMethod]
    public void RewritePermissionDoesNotAllowUninitializedReads()
    {
        var props = new RandomizerProperties();
        using (props.AllowRewrites())
        {
#if DEBUG
            Assert.Throws<InvalidOperationException>(() => _ = props.StartHearts);
#endif
            props.StartHearts = 4;
        }
        AssertProtected(props);
    }

    [TestMethod]
    public void DifficultyOverridesRestoreProtectionBeforeReturning()
    {
        var config = new RandomizerConfiguration { StartingAttackLevel = 3 };
        var props = config.Export(new Random(42), includeDifficulty: false);

        config.ApplyDifficultyOnlySettings(props, new Random(7));

        Assert.AreEqual(3, props.StartAtk);
#if DEBUG
        Assert.Throws<InvalidOperationException>(() => props.StartAtk = 4);
#endif
        AssertProtected(props);
    }

    [TestMethod]
    public void RandomStartingLocationKeepsItsNorthPalaceRoll()
    {
        var config = new RandomizerConfiguration { StartingLocation = StartingLocation.RANDOM };
        var outcomes = Enumerable.Range(0, 64).Select(seed => config.Export(new Random(seed)).StartingLocation).ToHashSet();

        Assert.Contains(StartingLocation.NORTH_PALACE, outcomes);
        Assert.Contains(StartingLocation.RANDOM, outcomes);
    }

    [TestMethod]
    public void RandomRoomPoolsAndDropRetriesReturnProtectedProperties()
    {
        var config = new RandomizerConfiguration
        {
            IncludeVanillaRooms = null,
            Includev4_0Rooms = false,
            Includev5_0Rooms = false,
            RandomizeDrops = true,
        };

        for (int seed = 0; seed < 1024; seed++)
        {
            var props = config.Export(new Random(seed));
            Assert.IsTrue(props.AllowVanillaRooms);
            Assert.IsTrue(props.Smallbluejar || props.Smallredjar || props.Small50 || props.Small100
                || props.Small200 || props.Small500 || props.Small1up || props.Smallkey);
            Assert.IsTrue(props.Largebluejar || props.Largeredjar || props.Large50 || props.Large100
                || props.Large200 || props.Large500 || props.Large1up || props.Largekey);
            AssertProtected(props);
        }
    }

    private static void AssertProtected(RandomizerProperties props)
    {
#if DEBUG
        Assert.Throws<InvalidOperationException>(() => props.StartHearts = 8);
#else
        props.StartHearts = 8;
#endif
    }
}
