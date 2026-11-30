using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace ArchipelagoTarkov.Client
{
    /// <summary>
    /// Gives Archipelago items (template ids starting "a9a9a9": lootsanity, the Lab's caches, Workbench crafts) the
    /// Archipelago token as their 3D model, instead of the plain barter item whose model their templates borrow. Every
    /// item object (loot on the ground, dropped items, the inspect view) comes from ObjectsFactory.CreateItemAsync;
    /// its result has the borrowed model's renderers hidden and the token added, sized and laid like the original.
    /// Item objects are pooled, so an object reused for a normal item gets its own model back.
    /// </summary>
    internal static class ArchipelagoModels
    {
        private const string StandInPrefix = "a9a9a9";
        private const string TokenName = "ArchipelagoToken";

        private static PropertyInfo _stringTemplateId;
        private static ManualLogSource _log;
        private static Mesh _mesh;
        private static Texture2D _atlas;
        private static Texture2D _flatNormal;
        private static Texture2D _grey;
        private static readonly Dictionary<Material, Material> Materials = new Dictionary<Material, Material>();
        private static bool _warned;

        public static void Install(ManualLogSource log)
        {
            _log = log;
            try
            {
                var factory = AccessTools.TypeByName("EFT.ObjectsFactory");
                var item = AccessTools.TypeByName("EFT.InventoryLogic.Item");
                var create = factory == null ? null : AccessTools.Method(factory, "CreateItemAsync");
                _stringTemplateId = item == null ? null : AccessTools.Property(item, "StringTemplateId");
                if (create == null || _stringTemplateId == null || create.ReturnType != typeof(Task<GameObject>))
                {
                    log.LogWarning("Archipelago: item model code not found in this game version; Archipelago Items keep the plain model.");
                    return;
                }

                new Harmony(Plugin.Guid + ".models").Patch(create,
                    postfix: new HarmonyMethod(typeof(ArchipelagoModels), nameof(CreateItemAsyncPostfix)));
                log.LogInfo("Archipelago: Archipelago Item models enabled.");
            }
            catch (Exception ex)
            {
                log.LogWarning($"Archipelago: could not hook item models ({ex.Message}); Archipelago Items keep the plain model.");
            }
        }

        // ObjectsFactory.CreateItemAsync(Item item, ...) -> Task<GameObject>
        private static void CreateItemAsyncPostfix(object __0, ref Task<GameObject> __result)
        {
            if (__0 == null || __result == null)
            {
                return;
            }

            bool ours;
            try
            {
                ours = _stringTemplateId.GetValue(__0, null) is string tpl && tpl.StartsWith(StandInPrefix, StringComparison.Ordinal);
            }
            catch
            {
                return;
            }

            __result = Dress(__result, ours);
        }

        // A finished task (the usual case) finishes this one at once; otherwise it continues on Unity's main thread.
        private static async Task<GameObject> Dress(Task<GameObject> created, bool ours)
        {
            var gameObject = await created;
            if (gameObject == null)
            {
                return null;
            }

            try
            {
                if (ours)
                {
                    Apply(gameObject);
                }
                else
                {
                    Restore(gameObject);
                }
            }
            catch (Exception ex)
            {
                if (!_warned)
                {
                    _warned = true;
                    _log?.LogWarning($"Archipelago: could not show the Archipelago model ({ex.Message}).");
                }
            }

            return gameObject;
        }

        private static void Apply(GameObject root)
        {
            var marker = root.GetComponent<ArchipelagoTokenMarker>();
            if (marker != null && marker.Token != null)
            {
                marker.Token.SetActive(true);
                foreach (var r in marker.Hidden)
                {
                    if (r != null)
                    {
                        r.enabled = false;
                    }
                }

                return;
            }

            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                return;
            }

            // The original model's size and middle, in the root's own space.
            var toRoot = root.transform.worldToLocalMatrix;
            var has = false;
            var bounds = new Bounds();
            Material source = null;
            var layer = root.layer;
            foreach (var r in renderers)
            {
                var filter = r.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                {
                    continue;
                }

                var m = toRoot * r.transform.localToWorldMatrix;
                var b = filter.sharedMesh.bounds;
                for (var c = 0; c < 8; c++)
                {
                    var corner = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents,
                        new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1)));
                    if (has)
                    {
                        bounds.Encapsulate(corner);
                    }
                    else
                    {
                        bounds = new Bounds(corner, Vector3.zero);
                        has = true;
                    }
                }

                if (source == null && r.sharedMaterial != null)
                {
                    source = r.sharedMaterial;
                    layer = r.gameObject.layer;
                }
            }

            if (!has || source == null)
            {
                return;
            }

            var token = new GameObject(TokenName) { layer = layer };
            token.transform.SetParent(root.transform, false);
            token.transform.localPosition = bounds.center;
            // Lie like the original: the token's flat axis along the original's thinnest one.
            var size = bounds.size;
            var thin = size.x <= size.y && size.x <= size.z ? Vector3.right : size.y <= size.z ? Vector3.up : Vector3.forward;
            token.transform.localRotation = Quaternion.FromToRotation(Vector3.up, thin);
            var across = Mathf.Max(Mathf.Max(size.x, size.y), size.z);
            var scale = Mathf.Clamp(across, 0.05f, 0.3f); // the mesh is about 1 unit across
            token.transform.localScale = Vector3.one * scale;
            token.AddComponent<MeshFilter>().sharedMesh = Mesh();
            var renderer = token.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = TokenMaterial(source);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

            marker = marker != null ? marker : root.AddComponent<ArchipelagoTokenMarker>();
            marker.Token = token;
            marker.Hidden.Clear();
            foreach (var r in renderers)
            {
                if (r.enabled)
                {
                    r.enabled = false;
                    marker.Hidden.Add(r);
                }
            }
        }

        private static void Restore(GameObject root)
        {
            var marker = root.GetComponent<ArchipelagoTokenMarker>();
            if (marker == null)
            {
                return;
            }

            if (marker.Token != null)
            {
                marker.Token.SetActive(false);
            }

            foreach (var r in marker.Hidden)
            {
                if (r != null)
                {
                    r.enabled = true;
                }
            }
        }

        private static Mesh Mesh() => _mesh != null ? _mesh : _mesh = ArchipelagoModel.Build();

        /// <summary>The original's material (so the game's own shader and lighting), with the token's colours.</summary>
        private static Material TokenMaterial(Material source)
        {
            if (Materials.TryGetValue(source, out var cached) && cached != null)
            {
                return cached;
            }

            _atlas = _atlas != null ? _atlas : ArchipelagoModel.Atlas();
            _flatNormal = _flatNormal != null ? _flatNormal : Solid(new Color(0.5f, 0.5f, 1f, 0.5f), "ArchipelagoFlatNormal");
            _grey = _grey != null ? _grey : Solid(new Color(0.35f, 0.35f, 0.35f, 0.35f), "ArchipelagoGrey");
            var material = new Material(source) { name = "ArchipelagoToken" };
            foreach (var name in material.GetTexturePropertyNames())
            {
                var lower = name.ToLowerInvariant();
                if (lower == "_maintex" || lower == "_basemap" || lower == "_albedo")
                {
                    material.SetTexture(name, _atlas);
                    material.SetTextureScale(name, Vector2.one);
                    material.SetTextureOffset(name, Vector2.zero);
                }
                else if (lower.Contains("bump") || lower.Contains("normal"))
                {
                    material.SetTexture(name, _flatNormal);
                }
                else if (material.GetTexture(name) != null && !lower.Contains("cube") && !lower.Contains("reflect"))
                {
                    material.SetTexture(name, _grey);
                }
            }

            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", Color.white);
            }

            Materials[source] = material;
            return material;
        }

        private static Texture2D Solid(Color colour, string name)
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = name };
            var pixels = new Color[16];
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = colour;
            }

            texture.SetPixels(pixels);
            texture.Apply(false, false);
            return texture;
        }
    }

    /// <summary>On a pooled item object: the token added to it and the original renderers it hid.</summary>
    internal sealed class ArchipelagoTokenMarker : MonoBehaviour
    {
        public GameObject Token;
        public readonly List<Renderer> Hidden = new List<Renderer>();
    }
}
