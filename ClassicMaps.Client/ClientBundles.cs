using System;
using System.Collections.Generic;
using UnityEngine;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Every bundle file is loaded here, asynchronously and once: a bundle can start loading at the menu and be waited for in the
    /// raid. AssetBundle.LoadFromFile would fail on a file whose asynchronous load is still running.
    /// </summary>
    internal static class ClientBundles
    {
        // One request per file: a second LoadFromFileAsync while the first is in flight (or loaded) fails with "another
        // AssetBundle with the same files is already loaded" and yields null. Every caller shares the first request.
        static readonly Dictionary<string, AssetBundleCreateRequest> Requests = new Dictionary<string, AssetBundleCreateRequest>(StringComparer.OrdinalIgnoreCase);

        static AssetBundleCreateRequest Request(string path)
        {
            if (!Requests.TryGetValue(path, out var request) || request == null)
                Requests[path] = request = AssetBundle.LoadFromFileAsync(path);
            return request;
        }

        /// <summary>Starts loading a bundle file without waiting for it, so it loads while something else does.</summary>
        internal static void Start(string path) => Request(path);

        /// <summary>Loads a bundle file once; later calls read the same request. Reading assetBundle finishes the load.</summary>
        internal static AssetBundle Load(string path)
        {
            var bundle = Request(path).assetBundle;
            if (bundle == null) Requests.Remove(path);   // a failed load is tried again next time, not remembered
            return bundle;
        }

        /// <summary>Unloads a bundle file, keeping its loaded assets, and forgets its request so the next Load reads it again.</summary>
        internal static void Unload(string path)
        {
            if (!Requests.Remove(path, out var request) || request == null) return;
            var bundle = request.assetBundle;
            if (bundle != null) bundle.Unload(false);
        }

        /// <summary>Every bundle loaded right now, game's and ours.</summary>
        internal static List<AssetBundle> Loaded()
        {
            var loaded = new List<AssetBundle>();
            foreach (var b in Resources.FindObjectsOfTypeAll<AssetBundle>())
                if (b != null) loaded.Add(b);
            return loaded;
        }
    }
}
