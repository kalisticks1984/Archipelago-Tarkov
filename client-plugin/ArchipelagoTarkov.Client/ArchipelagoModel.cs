using System.Collections.Generic;
using UnityEngine;

namespace ArchipelagoTarkov.Client
{
    /// <summary>
    /// Builds the Archipelago token: six coloured discs in a ring, like the Archipelago symbol, each with a dark rim and
    /// stacked like the symbol's circles (the bottom ones overlap the top ones). Made in code, so no asset bundle is
    /// needed. The mesh is about 1 unit across, centred on the origin with Y up; colours come from a small texture atlas
    /// (one swatch per colour) so it works with any textured shader.
    /// </summary>
    internal static class ArchipelagoModel
    {
        // The symbol's colours, clockwise from the top.
        private static readonly Color32[] Colours =
        {
            new Color32(201, 108, 120, 255), // red
            new Color32(114, 196, 112, 255), // green
            new Color32(201, 145, 200, 255), // violet
            new Color32(220, 155, 115, 255), // orange
            new Color32(108, 118, 186, 255), // blue
            new Color32(232, 222, 140, 255), // yellow
        };

        private static readonly Color32 Rim = new Color32(22, 20, 24, 255);

        // How high each disc sits: the symbol's lower circles are drawn over the upper ones.
        private static readonly int[] Stack = { 0, 1, 2, 3, 2, 1 };

        private const int Swatches = 8; // 6 colours, rim, spare
        private const float RingRadius = 0.30f;
        private const float DiscRadius = 0.215f;
        private const float CapInset = 0.022f; // the dark outline around each disc's face
        private const float Thickness = 0.06f;
        private const float StackStep = 0.012f;
        private const int Segments = 40;

        public static Texture2D Atlas()
        {
            var texture = new Texture2D(Swatches * 4, 4, TextureFormat.RGBA32, false);
            var pixels = new Color32[texture.width * texture.height];
            for (var x = 0; x < texture.width; x++)
            {
                var swatch = x / 4;
                var colour = swatch < Colours.Length ? Colours[swatch] : Rim;
                for (var y = 0; y < texture.height; y++)
                {
                    pixels[y * texture.width + x] = colour;
                }
            }

            texture.SetPixels32(pixels);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.name = "ArchipelagoTokenAtlas";
            texture.Apply(true, false);
            return texture;
        }

        public static Mesh Build()
        {
            var b = new Builder();
            for (var i = 0; i < Colours.Length; i++)
            {
                var angle = Mathf.Deg2Rad * (90f - i * 60f);
                var centre = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * RingRadius;
                var lift = Stack[i] * StackStep;
                var bottom = -Thickness / 2 + lift * 0.25f;
                var top = Thickness / 2 + lift;
                // Dark body: sides, the bottom, and the outline ring on top; the coloured face sits just above it.
                b.Cylinder(centre, DiscRadius, bottom, top);
                b.Disc(centre, DiscRadius - CapInset, top + 0.002f, true, i);
                b.Disc(centre, DiscRadius - CapInset, bottom - 0.002f, false, i);
            }

            var mesh = b.ToMesh();
            mesh.name = "ArchipelagoToken";
            return mesh;
        }

        private sealed class Builder
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<Vector2> _uvs = new List<Vector2>();
            private readonly List<int> _triangles = new List<int>();

            private static Vector2 Uv(int swatch) => new Vector2((swatch * 4 + 2) / (float)(Swatches * 4), 0.5f);

            private static Vector3 Point(Vector2 centre, float radius, float angle, float y) =>
                new Vector3(centre.x + Mathf.Cos(angle) * radius, y, centre.y + Mathf.Sin(angle) * radius);

            public void Disc(Vector2 centre, float radius, float y, bool up, int swatch)
            {
                var uv = Uv(swatch);
                var normal = up ? Vector3.up : Vector3.down;
                var first = _vertices.Count;
                Add(new Vector3(centre.x, y, centre.y), normal, uv);
                for (var s = 0; s <= Segments; s++)
                {
                    Add(Point(centre, radius, s * 2 * Mathf.PI / Segments, y), normal, uv);
                }

                for (var s = 0; s < Segments; s++)
                {
                    // Unity: clockwise seen from the front.
                    if (up)
                    {
                        Tri(first, first + s + 2, first + s + 1);
                    }
                    else
                    {
                        Tri(first, first + s + 1, first + s + 2);
                    }
                }
            }

            public void Cylinder(Vector2 centre, float radius, float bottom, float top)
            {
                var uv = Uv(6);
                var first = _vertices.Count;
                for (var s = 0; s <= Segments; s++)
                {
                    var angle = s * 2 * Mathf.PI / Segments;
                    var normal = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                    Add(Point(centre, radius, angle, bottom), normal, uv);
                    Add(Point(centre, radius, angle, top), normal, uv);
                }

                for (var s = 0; s < Segments; s++)
                {
                    var a = first + s * 2;
                    Tri(a, a + 1, a + 3);
                    Tri(a, a + 3, a + 2);
                }

                // The rim's top and bottom faces (the outline around the coloured face).
                RingFace(centre, radius, top, true);
                RingFace(centre, radius, bottom, false);
            }

            private void RingFace(Vector2 centre, float radius, float y, bool up)
            {
                var uv = Uv(6);
                var normal = up ? Vector3.up : Vector3.down;
                var first = _vertices.Count;
                Add(new Vector3(centre.x, y, centre.y), normal, uv);
                for (var s = 0; s <= Segments; s++)
                {
                    Add(Point(centre, radius, s * 2 * Mathf.PI / Segments, y), normal, uv);
                }

                for (var s = 0; s < Segments; s++)
                {
                    if (up)
                    {
                        Tri(first, first + s + 2, first + s + 1);
                    }
                    else
                    {
                        Tri(first, first + s + 1, first + s + 2);
                    }
                }
            }

            private void Add(Vector3 v, Vector3 n, Vector2 uv)
            {
                _vertices.Add(v);
                _normals.Add(n);
                _uvs.Add(uv);
            }

            private void Tri(int a, int b, int c)
            {
                _triangles.Add(a);
                _triangles.Add(b);
                _triangles.Add(c);
            }

            public Mesh ToMesh()
            {
                var mesh = new Mesh();
                mesh.SetVertices(_vertices);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uvs);
                mesh.SetTriangles(_triangles, 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                return mesh;
            }
        }
    }
}
