using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ClassicMaps.Shared;
using EFT.UI.Matchmaker;
using EFT.UI.Screens;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Events;
using EFT.UI;
using SelectionController = EFT.UI.Matchmaker.MatchMakerSelectionLocationScreen.SelectionLocationScreenController;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Asks which variant to load before the map screen advances. On 5.0 the Next and Ready buttons
    /// are rewired once per screen: a detour on ShowNextScreen/ShowReadyScreen never fires, because
    /// they live on a generic base whose il2cpp body is shared, and the per-button lambdas are not a
    /// safe target either. Nothing else on 5.0 owns these listeners.
    /// </summary>
    internal static class MapVariantPrompt
    {
        static readonly HashSet<IntPtr> Rewired = new HashSet<IntPtr>();

        // Converted listeners are kept alive here; the native side holds only a handle.
        static readonly List<UnityAction> Listeners = new List<UnityAction>();

        internal static void Install()
        {
            new ScreenShowPatch().Enable();
            Plugin.Log.LogInfo("[CM] map prompt armed");
        }

        internal sealed class ScreenShowPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
                typeof(MatchMakerSelectionLocationScreen), nameof(MatchMakerSelectionLocationScreen.Show), new[] { typeof(SelectionController) });

            [PatchPostfix]
            static void Postfix(MatchMakerSelectionLocationScreen __instance)
            {
                try { Rewire(__instance); }
                catch (Exception e) { Plugin.Log.LogError($"[CM] could not rewire the map screen buttons; no map prompt: {e}"); }
            }
        }

        static void Rewire(MatchMakerSelectionLocationScreen screen)
        {
            if (screen == null || !Rewired.Add(screen.Pointer)) return;

            Replace(screen._acceptButton, () => OnAdvance(screen, ready: false));
            Replace(screen._readyButton, () => OnAdvance(screen, ready: true));
            Plugin.Log.LogInfo("[CM] map screen Next and Ready rewired");
        }

        static void Replace(DefaultUIButton button, Action onClick)
        {
            var clicked = button?.OnClick;
            if (clicked == null) return;
            clicked.RemoveAllListeners();
            var listener = (UnityAction)onClick;
            Listeners.Add(listener);
            clicked.AddListener(listener);
        }

        // The controller is read at click time, from the screen, because a screen is reused.
        static void OnAdvance(MatchMakerSelectionLocationScreen screen, bool ready)
        {
            var controller = screen.ScreenController;
            Action advance = () =>
            {
                try
                {
                    Plugin.Log.LogInfo($"[CM] advancing ({(ready ? "Ready" : "Next")}) with raidMode={controller?.RaidSettings?.RaidMode}");
                    if (ready) controller.ShowReadyScreen(); else controller.ShowNextScreen();
                }
                catch (Exception e) { Plugin.Log.LogError($"[CM] advancing the map screen failed: {e}"); }
            };

            try
            {
                var locationId = controller?.RaidSettings?.SelectedLocation?.Id ?? "";
                var map = ClientMaps.Set.For(locationId);
                // RaidMode is what the menu gates the insurance screen on (Online only); logged because the
                // first raid of a session skips insurance and nothing yet says why.
                var settings = controller?.RaidSettings;
                Plugin.Log.LogInfo($"[CM] {(ready ? "Ready" : "Next")}: location '{(locationId.Length == 0 ? "none" : locationId)}', managed={map != null}, ask={ClientMaps.Prompt}, "
                                   + $"raidMode={settings?.RaidMode}, pmc={settings?.IsPmc}");
                if (map == null) { advance(); return; }

                if (!ClientMaps.Prompt) { Choose(ClientMaps.DefaultFor(map), locationId, map, advance, "config"); return; }
                Ask(map, locationId, advance);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[CM] map prompt failed, the screen advances unprompted: {e}");
                advance();
            }
        }

        static void Ask(ManagedMap map, string locationId, Action proceed)
        {
            MapChoiceWindow.Show("CHOOSE YOUR " + map.DisplayName.ToUpperInvariant(), TilesFor(map), ClientMaps.DefaultFor(map),
                choice =>
                {
                    if (choice == null) { Plugin.Log.LogDebug("[CM] cancelled; staying on the map screen"); return; }
                    Choose(choice, locationId, map, proceed, "player");
                });
        }

        /// <summary>One tile per variant the map offers, in its order; a tile without its own picture shows the game's preview.</summary>
        internal static List<ChoiceTile> TilesFor(ManagedMap map)
        {
            var preview = FindPreview(map.Key);
            var tiles = new List<ChoiceTile>();
            foreach (var option in map.Variants)
                tiles.Add(new ChoiceTile
                {
                    Id = option.Id,
                    Label = VariantDisplay.For(map, option.Id),
                    Description = option.Description,
                    Picture = TileImage(option.Tile) ?? preview,
                    Warnings = ClientMaps.WarningsFor(map, option.Id),
                });
            return tiles;
        }

        static void Choose(string variant, string locationId, ManagedMap map, Action proceed, string source)
        {
            try
            {
                // Post first, record second, and record only what came back: a choice the server
                // never stored has this client loading scenes the host is not serving data for.
                var recorded = VariantSync.Post(locationId, variant);
                if (recorded == null)
                {
                    Plugin.Log.LogError($"[CM] the server did not acknowledge '{variant}' for '{locationId}'; "
                                        + "no choice recorded, this raid loads whatever the table is serving");
                }
                else
                {
                    RaidChoice.Set(locationId, recorded);
                    Plugin.Log.LogInfo($"[CM] {source} chose {VariantDisplay.For(map, recorded)}");

                    // Here and not on the load path: the raid is not even created yet.
                    RaidChoice.Apply(locationId, recorded, "the map screen");
                    // The server recorded a version this client cannot load; tell it what loads, so the raid is built from the same tables.
                    if (RaidChoice.SessionChoice != MapVariant.Normalise(recorded)) VariantSync.Post(locationId, RaidChoice.SessionChoice);
                }
            }
            catch (Exception e)
            {
                // The window is already gone, so a throw here would leave the player unable to start
                // the raid at all.
                Plugin.Log.LogError($"[CM] recording the choice failed, the raid continues on whatever the server serves: {e}");
            }
            proceed();
        }

        // One screenshot per variant; a missing or undecodable file falls back to the game's own preview.
        static readonly Dictionary<string, Sprite> Tiles = new Dictionary<string, Sprite>();

        internal static Sprite TileImage(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (Tiles.TryGetValue(path, out var cached)) return cached;

            Sprite sprite = null;
            try
            {
                if (File.Exists(path))
                {
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (texture.LoadImage(new Il2CppStructArray<byte>(File.ReadAllBytes(path))))
                    {
                        texture.hideFlags = HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
                        sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                        sprite.hideFlags = HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
                        Plugin.Log.LogDebug($"[CM] tile image {path} {texture.width}x{texture.height}");
                    }
                    else Plugin.Log.LogWarning($"[CM] {path} did not decode as an image");
                }
            }
            catch (Exception e)
            {
                // The tile falls back to the preview.
                Plugin.Log.LogWarning($"[CM] could not load tile {path}: {e.GetType().Name}: {e.Message}");
                sprite = null;
            }

            Tiles[path] = sprite;
            return sprite;
        }

        static readonly HashSet<string> _previewReported = new HashSet<string>();

        // The largest loaded sprite whose name mentions the map key. Searched globally because the
        // prefix runs from the controller and has no screen reference.
        internal static Sprite FindPreview(string key)
        {
            Sprite best = null;
            var bestArea = -1f;
            foreach (var s in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (s == null || (s.name ?? "").IndexOf(key, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var area = s.rect.width * s.rect.height;
                if (area > bestArea) { best = s; bestArea = area; }
            }

            if (_previewReported.Add(key))
            {
                Plugin.Log.LogDebug(best == null
                    ? $"[CM] no '{key}' preview sprite found; the tiles show a flat colour"
                    : $"[CM] preview sprite '{best.name}' {best.rect.width}x{best.rect.height}");
            }

            return best;
        }
    }
}
