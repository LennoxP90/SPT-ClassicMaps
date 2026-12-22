using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests;

// The fixtures are the exact contents of factory_day_preset.bundle and factory_night_preset.bundle
// as shipped by the SPT 4.1 client, read on 2026-09-14.
public class FactoryScenesTests
{
    const string C = "Assets/Content/Locations/Factory_Rework/";

    static readonly string[] ShippedDay = { C + "Factory_Rework_Day_Scripts.unity", C + "Factory_Rework_Day_Light.unity" };
    static readonly string[] ShippedNight = { C + "Factory_Rework_Night_Scripts.unity", C + "Factory_Rework_Night_Light.unity" };
    static readonly string[] ShippedDayCulling = { C + "Factory_Rework_Quests.unity", C + "Factory_Rework_Day_Culling.unity" };
    static readonly string[] ShippedNightCulling = { C + "Factory_Rework_Night_Quests.unity", C + "Factory_Rework_Night_Culling.unity" };

    static readonly string[] ShippedBase =
    {
        C + "Factory_Rework_Areas.unity", C + "Factory_Rework_Main_Building.unity",
        C + "Factory_Rework_Basement.unity", C + "Factory_Rework_Admin_Office.unity",
        C + "Factory_Rework_Laboratory.unity", C + "Factory_Rework_Background.unity",
        C + "Factory_Rework_DesignStuff.unity", C + "Factory_Rework_DesignMain.unity",
        C + "Factory_Rework_AI.unity", C + "Factory_Sound_Rework.unity",
    };

    [Fact]
    public void ClassifiesEachShippedPreset()
    {
        Assert.Equal(PresetKind.Day, FactoryScenes.Classify(ShippedDay));
        Assert.Equal(PresetKind.Night, FactoryScenes.Classify(ShippedNight));
        Assert.Equal(PresetKind.Base, FactoryScenes.Classify(ShippedBase));
        Assert.Equal(PresetKind.Culling, FactoryScenes.Classify(ShippedDayCulling));
        Assert.Equal(PresetKind.Culling, FactoryScenes.Classify(ShippedNightCulling));
    }

    [Fact]
    public void AnotherMapsPresetIsNotOurs()
    {
        Assert.Equal(PresetKind.NotOurs, FactoryScenes.Classify(new[] { "Assets/Content/Locations/Shopping_Mall/Shopping_Mall_AI.unity" }));
        Assert.Equal(PresetKind.NotOurs, FactoryScenes.Classify(new string[] { null }));
        Assert.Equal(PresetKind.NotOurs, FactoryScenes.Classify(new string[0]));
    }

    // The night culling child declares ServerName "factory4_day". Classification must read the paths.
    [Fact]
    public void ClassificationIgnoresServerName()
    {
        Assert.Equal(PresetKind.Culling, FactoryScenes.Classify(ShippedNightCulling));
    }

    // Day and Night culling both contain "Day"/"Night" in their names, so ordering inside Classify
    // matters: Culling has to be tested first.
    [Fact]
    public void CullingIsNotMistakenForDayOrNight()
    {
        Assert.NotEqual(PresetKind.Day, FactoryScenes.Classify(ShippedDayCulling));
        Assert.NotEqual(PresetKind.Night, FactoryScenes.Classify(ShippedNightCulling));
    }

    [Fact]
    public void ClassicBaseIsTheEventsSixScenesSharedByDayAndNight()
    {
        Assert.Equal(new[]
        {
            "Assets/Content/Locations/Factory_event/Factory_Event.unity",
            "Assets/Content/Locations/Factory_event/Factory_Event_Scripts.unity",
            "Assets/Content/Locations/Factory_event/Factory_Event_AI.unity",
            "Assets/Content/Locations/Factory_event/Factory_Event_DesignStuff.unity",
            "Assets/Content/Locations/Factory_event/Factory_Event_new.unity",
            "Assets/Content/Locations/Factory_event/Factory_Event_Sound.unity",
        }, FactoryScenes.ClassicPathsFor(PresetKind.Base));
    }

    // The event ships one lighting scene pair; night loads it too.
    [Fact]
    public void DayAndNightBothLoadTheEventsDayLighting()
    {
        var day = new[] { "Assets/Content/Locations/Factory_event/Factory_Event_Day.unity",
                          "Assets/Content/Locations/Factory_event/Factory_Event_Day_Location.unity" };
        Assert.Equal(day, FactoryScenes.ClassicPathsFor(PresetKind.Day));
        Assert.Equal(day, FactoryScenes.ClassicPathsFor(PresetKind.Night));
    }

    // The event carries its own culling scene, so the culling child is rewritten rather than emptied.
    [Fact]
    public void CullingLoadsTheEventsCulling()
    {
        Assert.Equal(new[] { "Assets/Content/Locations/Factory_event/Factory_Event_Culling.unity" },
                     FactoryScenes.ClassicPathsFor(PresetKind.Culling));
    }

    // The swap replaces a list rather than renaming entries, so every classic list must be no longer
    // than the shipped one it replaces. Otherwise a key object would have to be constructed.
    [Fact]
    public void EveryClassicListFitsInsideTheShippedOneItReplaces()
    {
        Assert.True(FactoryScenes.ClassicPathsFor(PresetKind.Day).Count <= ShippedDay.Length);
        Assert.True(FactoryScenes.ClassicPathsFor(PresetKind.Night).Count <= ShippedNight.Length);
        Assert.True(FactoryScenes.ClassicPathsFor(PresetKind.Base).Count <= ShippedBase.Length);
        Assert.True(FactoryScenes.ClassicPathsFor(PresetKind.Culling).Count <= ShippedDayCulling.Length);
    }

    [Fact]
    public void ClassicPathsAreRecognisedAsClassic()
    {
        Assert.True(FactoryScenes.IsClassicPath("Assets/Content/Locations/Factory/Factory.unity"));
        Assert.False(FactoryScenes.IsClassicPath(null));
    }

    // Factory_Rework_* paths start with the classic prefix as a string, so a naive StartsWith on
    // "Assets/Content/Locations/Factory" would classify every current path as classic.
    [Fact]
    public void CurrentPathsAreNotMistakenForClassic()
    {
        foreach (var path in ShippedBase) Assert.False(FactoryScenes.IsClassicPath(path));
    }

    [Theory]
    [InlineData("Factory", true)]
    [InlineData("Factory_Sound", true)]
    [InlineData("Factory_Rework_Areas", true)]
    [InlineData("Factory_Sound_Rework", true)]
    [InlineData("Shopping_Mall_AI", false)]
    [InlineData("custom_factoryStorageZone", false)]
    [InlineData("Custom_ChemicalFactory", false)]
    [InlineData("Custom_Construction_Factory", false)]
    [InlineData(null, false)]
    public void FactorySceneNamesAreRecognisedWithoutClaimingOtherMaps(string name, bool expected)
    {
        Assert.Equal(expected, FactoryScenes.IsFactoryScene(name));
    }

    [Fact]
    public void BothFactoryLocationIdsAreCovered()
    {
        Assert.Equal(new[] { "factory4_day", "factory4_night" }, FactoryScenes.ServerNames);
    }
}
