using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>生成与 PC 登录布局比例一致的小圆角按钮，避免高分辨率原图经九宫格缩放后端部变形。</summary>
    internal static class PcLoginButtonGenerator
    {
        private const int MainWidth = 480;
        private const int UtilityWidth = 228;
        private const int Height = 81;
        private const float CornerRadius = 10;

        /// <summary>生成登录页使用的四张确定性按钮底图；内容未变化时不重复写入资源。</summary>
        public static void EnsureGenerated(string outputRoot)
        {
            Write(outputRoot + "/button_gold.png", MainWidth, Gold());
            Write(outputRoot + "/button_white.png", MainWidth, White());
            Write(outputRoot + "/button_facebook_blue.png", MainWidth, Facebook());
            Write(outputRoot + "/button_utility.png", UtilityWidth, Utility());
        }

        /// <summary>生成带抗锯齿透明边缘、垂直渐变和描边的小圆角矩形。</summary>
        private static void Write(string assetPath, int width, ButtonStyle style)
        {
            var texture = new Texture2D(width, Height, TextureFormat.RGBA32, false, true);
            var pixels = new Color32[width * Height];
            var halfSize = new Vector2(width * .5f, Height * .5f);
            var innerHalfSize = halfSize - Vector2.one * style.strokeWidth;
            float innerRadius = Mathf.Max(0, CornerRadius - style.strokeWidth);

            for (int y = 0; y < Height; y++)
            {
                float gradient = (y + .5f) / Height;
                Color fill = Color.Lerp(style.bottom, style.top, gradient);
                for (int x = 0; x < width; x++)
                {
                    var point = new Vector2(x + .5f, y + .5f) - halfSize;
                    float outerCoverage = Coverage(RoundedRectangleDistance(point, halfSize, CornerRadius));
                    float innerCoverage = Coverage(RoundedRectangleDistance(point, innerHalfSize, innerRadius));
                    float outline = outerCoverage > 0 ? Mathf.Clamp01((outerCoverage - innerCoverage) / outerCoverage) : 0;
                    Color color = Color.Lerp(fill, style.outline, outline);
                    color.a = outerCoverage;
                    pixels[y * width + x] = color;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            byte[] png = texture.EncodeToPNG();
            Object.DestroyImmediate(texture);

            string absolutePath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, assetPath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(absolutePath));
            if (File.Exists(absolutePath) && File.ReadAllBytes(absolutePath).SequenceEqual(png))
            {
                return;
            }

            File.WriteAllBytes(absolutePath, png);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }

        /// <summary>计算像素到圆角矩形边缘的有符号距离。</summary>
        private static float RoundedRectangleDistance(Vector2 point, Vector2 halfSize, float radius)
        {
            Vector2 distance = new Vector2(Mathf.Abs(point.x), Mathf.Abs(point.y)) - halfSize + Vector2.one * radius;
            return new Vector2(Mathf.Max(distance.x, 0), Mathf.Max(distance.y, 0)).magnitude + Mathf.Min(Mathf.Max(distance.x, distance.y), 0) - radius;
        }

        /// <summary>把边缘一像素范围转换为抗锯齿覆盖率。</summary>
        private static float Coverage(float distance)
        {
            return Mathf.Clamp01(.5f - distance);
        }

        private static ButtonStyle Gold()
        {
            return new ButtonStyle(new Color(.99f, .89f, .58f), new Color(.80f, .63f, .28f), new Color(1, .93f, .68f), 2);
        }

        private static ButtonStyle White()
        {
            return new ButtonStyle(Color.white, new Color(.90f, .90f, .90f), new Color(.72f, .74f, .75f), 1.5f);
        }

        private static ButtonStyle Facebook()
        {
            return new ButtonStyle(new Color(.10f, .47f, 1), new Color(0, .29f, .91f), new Color(.22f, .60f, 1), 1.5f);
        }

        private static ButtonStyle Utility()
        {
            return new ButtonStyle(new Color(.04f, .23f, .17f), new Color(.01f, .10f, .075f), new Color(.91f, .79f, .45f), 3);
        }

        private readonly struct ButtonStyle
        {
            public readonly Color top;
            public readonly Color bottom;
            public readonly Color outline;
            public readonly float strokeWidth;

            public ButtonStyle(Color top, Color bottom, Color outline, float strokeWidth)
            {
                this.top = top;
                this.bottom = bottom;
                this.outline = outline;
                this.strokeWidth = strokeWidth;
            }
        }
    }
}
