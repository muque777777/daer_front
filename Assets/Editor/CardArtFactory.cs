using System.IO;
using UnityEditor;
using UnityEngine;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// 生成长牌牌面资源：象牙色牌框 + 红色牌背，导入为 9 宫格 Sprite。
    /// 资源路径：Assets/Resources/Cards。
    /// </summary>
    public static class CardArtFactory
    {
        public const string Folder = "Assets/Resources/Cards";
        public const string FramePath = Folder + "/CardFrame.png";
        public const string BackPath = Folder + "/CardBack.png";

        private const int Width = 160;
        private const int Height = 240;
        private const float CornerRadius = 18f;
        private const float BorderWidth = 6f;

        private static readonly Color32 Ivory = new Color32(0xF7, 0xF0, 0xDC, 0xFF);
        private static readonly Color32 FrameDark = new Color32(0x24, 0x3A, 0x32, 0xFF);
        private static readonly Color32 Gold = new Color32(0xC9, 0xA4, 0x5C, 0xFF);
        private static readonly Color32 BackRed = new Color32(0xA8, 0x26, 0x1F, 0xFF);
        private static readonly Color32 BackDarkRed = new Color32(0x7E, 0x1A, 0x16, 0xFF);
        private static readonly Color32 Clear = new Color32(0, 0, 0, 0);

        public static void Generate()
        {
            UIKit.EnsureFolder(Folder);

            WriteTexture(Width, Height, FramePixel, FramePath);
            WriteTexture(Width, Height, BackPixel, BackPath);

            AssetDatabase.Refresh();
            ConfigureImporter(FramePath, new Vector4(20f, 20f, 20f, 20f));
            ConfigureImporter(BackPath, Vector4.zero);
            AssetDatabase.SaveAssets();
        }

        public static Sprite LoadFrame()
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>(FramePath);
        }

        public static Sprite LoadBack()
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>(BackPath);
        }

        private static Color32 FramePixel(float px, float py, Color32 source)
        {
            float outer = RoundedRect(px, py, Width * 0.5f - 2f, Height * 0.5f - 2f, CornerRadius);
            if (outer > 0.75f) return Clear;

            float alpha = outer > 0f ? 1f - outer / 0.75f : 1f;
            Color32 color;

            if (outer > -BorderWidth)
            {
                color = FrameDark;
            }
            else
            {
                float inner = RoundedRect(px, py, Width * 0.5f - 12f, Height * 0.5f - 12f, 10f);
                color = inner > -2f ? Gold : Ivory;
            }

            color.a = (byte)(color.a * alpha);
            return color;
        }

        private static Color32 BackPixel(float px, float py, Color32 source)
        {
            float outer = RoundedRect(px, py, Width * 0.5f - 2f, Height * 0.5f - 2f, CornerRadius);
            if (outer > 0.75f) return Clear;

            float alpha = outer > 0f ? 1f - outer / 0.75f : 1f;
            Color32 color;

            if (outer > -BorderWidth)
            {
                color = Gold;
            }
            else
            {
                float inner = RoundedRect(px, py, Width * 0.5f - 12f, Height * 0.5f - 12f, 12f);
                color = inner > -3f ? Gold : BackRed;
            }

            // 中央菱形纹样
            float diamond = Mathf.Abs(px) / (Width * 0.24f) + Mathf.Abs(py) / (Height * 0.28f);
            if (diamond < 1.02f && diamond > 0.9f) color = Gold;
            else if (diamond <= 0.9f) color = BackDarkRed;

            // 四角金色小方块
            if (Mathf.Abs(Mathf.Abs(px) - Width * 0.3f) < 4f &&
                Mathf.Abs(Mathf.Abs(py) - Height * 0.36f) < 4f)
                color = Gold;

            color.a = (byte)(color.a * alpha);
            return color;
        }

        private static float RoundedRect(float px, float py, float halfW, float halfH, float radius)
        {
            float qx = Mathf.Abs(px) - halfW + radius;
            float qy = Mathf.Abs(py) - halfH + radius;
            float ax = Mathf.Max(qx, 0f);
            float ay = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay) + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        private static void WriteTexture(int width, int height,
            System.Func<float, float, Color32, Color32> pixel, string assetPath)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color32[width * height];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float px = x - (width - 1) * 0.5f;
                    float py = y - (height - 1) * 0.5f;
                    pixels[y * width + x] = pixel(px, py, Clear);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();

            string absolutePath = Path.Combine(Application.dataPath, assetPath.Substring("Assets/".Length));
            Directory.CreateDirectory(Path.GetDirectoryName(absolutePath) ?? Application.dataPath);
            File.WriteAllBytes(absolutePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }

        private static void ConfigureImporter(string assetPath, Vector4 border)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 100f;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = TextureWrapMode.Clamp;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteBorder = border;
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }
    }
}
