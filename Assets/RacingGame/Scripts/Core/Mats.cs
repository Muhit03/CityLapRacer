using System.Collections.Generic;
using UnityEngine;

namespace RacingGame
{
    /// <summary>
    /// Creates materials and procedural textures at runtime.
    /// The lit material is cloned from Unity's own default primitive material, so the game
    /// renders correctly in both the Built-in Render Pipeline and URP (no pink materials).
    /// </summary>
    public static class Mats
    {
        static Material litTemplate;
        static Shader unlitShader;

        struct GlowEntry { public Material Mat; public Color FullEmission; }
        static readonly List<GlowEntry> nightGlow = new List<GlowEntry>();

        static Material LitTemplate
        {
            get
            {
                if (litTemplate == null)
                {
                    var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    litTemplate = new Material(probe.GetComponent<MeshRenderer>().sharedMaterial);
                    Object.DestroyImmediate(probe);
                }
                return litTemplate;
            }
        }

        public static void ClearRegistry() { nightGlow.Clear(); }

        /// <summary>Plain lit (PBR) material with a colour.</summary>
        public static Material Lit(Color color, float smoothness = 0.1f, float metallic = 0f)
        {
            var m = new Material(LitTemplate) { color = color };
            m.mainTexture = null;
            SetSmoothness(m, smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            return m;
        }

        /// <summary>Lit material with a texture and tiling.</summary>
        public static Material Textured(Texture2D tex, Vector2 tiling, float smoothness = 0.1f, Color? tint = null)
        {
            var m = Lit(tint ?? Color.white, smoothness);
            m.mainTexture = tex;
            m.mainTextureScale = tiling;
            return m;
        }

        /// <summary>Lit material that can glow (emission). Starts with emission off.</summary>
        public static Material Emissive(Color baseColor, Texture2D emissionMap = null)
        {
            var m = Lit(baseColor, 0.4f);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            if (emissionMap != null && m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", emissionMap);
            SetEmission(m, Color.black);
            return m;
        }

        public static void SetEmission(Material m, Color c)
        {
            if (m != null && m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c);
        }

        public static void SetSmoothness(Material m, float s)
        {
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", s);   // URP
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", s);   // Built-in Standard
        }

        /// <summary>Unlit, alpha-blended material (used for rain streaks and nitro flames).</summary>
        public static Material Unlit(Color c)
        {
            if (unlitShader == null) unlitShader = Shader.Find("Sprites/Default");
            var m = new Material(unlitShader) { color = c };
            return m;
        }

        /// <summary>Registers a material that should light up at night (windows, lamps).</summary>
        public static void RegisterNightGlow(Material m, Color fullEmission)
        {
            nightGlow.Add(new GlowEntry { Mat = m, FullEmission = fullEmission });
        }

        /// <summary>0 = day (no glow) .. 1 = full night glow.</summary>
        public static void ApplyNightGlow(float amount)
        {
            for (int i = 0; i < nightGlow.Count; i++)
                SetEmission(nightGlow[i].Mat, nightGlow[i].FullEmission * amount);
        }

        // ------------------------------------------------------------------ procedural textures

        public static Texture2D Noise(int size, Color a, Color b, float scale, int seed, float speckle = 0.15f)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var rng = new System.Random(seed);
            float ox = rng.Next(0, 1000), oy = rng.Next(0, 1000);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // tileable noise: sample a torus-like wrap by blending four offsets
                    float u = (float)x / size, v = (float)y / size;
                    float n = TileablePerlin(u, v, scale, ox, oy);
                    n += ((float)rng.NextDouble() - 0.5f) * speckle;
                    px[y * size + x] = Color.Lerp(a, b, Mathf.Clamp01(n));
                }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        static float TileablePerlin(float u, float v, float scale, float ox, float oy)
        {
            float s = scale;
            float a = Mathf.PerlinNoise(ox + u * s, oy + v * s);
            float b = Mathf.PerlinNoise(ox + (u - 1f) * s, oy + v * s);
            float c = Mathf.PerlinNoise(ox + u * s, oy + (v - 1f) * s);
            float d = Mathf.PerlinNoise(ox + (u - 1f) * s, oy + (v - 1f) * s);
            float ab = Mathf.Lerp(a, b, u), cd = Mathf.Lerp(c, d, u);
            return Mathf.Lerp(ab, cd, v);
        }

        public static Texture2D Checker(int cellsX, int cellsY, int cellPx = 8)
        {
            int w = cellsX * cellPx, h = cellsY * cellPx;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    tex.SetPixel(x, y, ((x / cellPx + y / cellPx) % 2 == 0) ? Color.white : new Color(0.05f, 0.05f, 0.05f));
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// 4x4 grid of windows. Returns the facade texture; emission map (lit windows) via out param.
        /// </summary>
        public static Texture2D Windows(int seed, out Texture2D emissionMap)
        {
            const int cell = 32, n = 4, size = cell * n;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
            emissionMap = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
            var rng = new System.Random(seed);
            var lit = new bool[n, n];
            var warm = new Color[n, n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    lit[i, j] = rng.NextDouble() < 0.6;
                    warm[i, j] = Color.Lerp(new Color(1f, 0.85f, 0.55f), new Color(0.75f, 0.85f, 1f), (float)rng.NextDouble() * 0.5f);
                }

            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int cx = x / cell, cy = y / cell, lx = x % cell, ly = y % cell;
                    bool window = lx >= 6 && lx < 26 && ly >= 7 && ly < 27;
                    bool frame = !window && lx >= 4 && lx < 28 && ly >= 5 && ly < 29;
                    Color wall = Color.white * (0.92f + 0.08f * Mathf.PerlinNoise(x * 0.2f, y * 0.2f));
                    wall.a = 1f;
                    Color c = window ? new Color(0.18f, 0.22f, 0.28f) : frame ? new Color(0.55f, 0.55f, 0.58f) : wall;
                    tex.SetPixel(x, y, c);
                    emissionMap.SetPixel(x, y, window && lit[cx, cy] ? warm[cx, cy] : Color.black);
                }
            tex.Apply(true);
            emissionMap.Apply(true);
            return tex;
        }
    }
}
