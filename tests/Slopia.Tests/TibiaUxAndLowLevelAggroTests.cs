using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class TibiaUxAndLowLevelAggroTests
{
    [Theory]
    [InlineData(1, 9, false, false, true)]
    [InlineData(2, 15, false, false, true)]
    [InlineData(10, 18, false, false, true)]
    [InlineData(10, 17, false, false, false)]
    [InlineData(10, 10, false, false, false)]
    [InlineData(15, 10, false, false, false)]
    [InlineData(1, 50, true, false, false)]   // Chefes de Masmorra/Raide ainda atacam!
    [InlineData(1, 50, false, true, false)]   // Guardiões de Baú ainda defendem o baú!
    public void ShouldMonsterIgnorePlayerByLevel_RespectsMarginAndBossExceptions(
        int monsterLevel,
        int playerLevel,
        bool isBoss,
        bool isChestGuard,
        bool expectedIgnore)
    {
        var actual = WorldSimulation.ShouldMonsterIgnorePlayerByLevel(
            monsterLevel,
            playerLevel,
            isBoss,
            isChestGuard);

        Assert.Equal(expectedIgnore, actual);
    }
}
