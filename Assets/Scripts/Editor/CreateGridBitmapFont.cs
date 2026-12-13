using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

public static class CreateGridBitmapFont
{
    private const string MenuPath = "Assets/Create/TextMeshPro/Grid Bitmap Font (8x4)";
    private const int Columns = 8;
    private const int Rows = 4;

    // Top-to-bottom rows, left-to-right columns in the supplied sheet.
    private const string Characters = "0123456789+\u2212\u00D7\u00F7=%()[]<>.,:/\u00B1\u221A\u221E!?*";

    [MenuItem(MenuPath, false, 120)]
    public static void CreateFont()
    {
        var texture = Selection.activeObject as Texture2D;
        string texturePath = AssetDatabase.GetAssetPath(texture);
        if (texture == null || !texturePath.StartsWith("Assets/", StringComparison.Ordinal))
        {
            Debug.LogError("Select the whole transparent PNG under Assets first.");
            return;
        }

        if (Mathf.Abs((float)texture.width / texture.height - 2f) > 0.01f)
        {
            Debug.LogError("This tool requires the supplied 8-column, 4-row, 2:1 glyph sheet.");
            return;
        }

        Shader shader = Shader.Find("TextMeshPro/Bitmap Custom Atlas");
        if (shader == null)
        {
            Debug.LogError("Import TMP Essential Resources first. Missing TextMeshPro/Bitmap Custom Atlas shader.");
            return;
        }

        string outputPath = AssetDatabase.GenerateUniqueAssetPath(
            Path.ChangeExtension(texturePath, null) + " Bitmap Font.asset");
        var font = ScriptableObject.CreateInstance<TMP_FontAsset>();
        var material = new Material(shader);
        bool created = false;

        try
        {
            font.name = texture.name + " Bitmap Font";
            material.name = font.name + " Material";
            material.mainTexture = texture;
            material.SetColor("_FaceColor", Color.white);
            font.material = material;
            font.atlasPopulationMode = AtlasPopulationMode.Static;
            font.atlasTextures = new[] { texture };
            font.isMultiAtlasTexturesEnabled = false;

            // These TMP 3.0.x properties expose internal setters.
            // Configure their serialized fields using Unity's editor API.
            var serializedFont = new SerializedObject(font);
            serializedFont.FindProperty("m_Version").stringValue = "1.1.0";
            serializedFont.FindProperty("m_AtlasWidth").intValue = texture.width;
            serializedFont.FindProperty("m_AtlasHeight").intValue = texture.height;
            serializedFont.FindProperty("m_AtlasPadding").intValue = 0;
            serializedFont.FindProperty("m_AtlasRenderMode").intValue = (int)GlyphRenderMode.SMOOTH_HINTED;
            serializedFont.ApplyModifiedPropertiesWithoutUndo();

            float cellWidth = (float)texture.width / Columns;
            float cellHeight = (float)texture.height / Rows;
            float ascent = cellHeight * 0.85f;
            font.faceInfo = new FaceInfo
            {
                familyName = font.name,
                styleName = "Regular",
                pointSize = Mathf.RoundToInt(cellHeight),
                scale = 1f,
                lineHeight = cellHeight,
                ascentLine = ascent,
                capLine = cellHeight * 0.8f,
                meanLine = cellHeight * 0.5f,
                baseline = 0f,
                descentLine = ascent - cellHeight,
                tabWidth = cellWidth * 2f
            };

            for (int i = 0; i < Characters.Length; i++)
            {
                int column = i % Columns;
                int row = i / Columns;
                int left = Mathf.RoundToInt(column * cellWidth);
                int right = Mathf.RoundToInt((column + 1) * cellWidth);
                int top = texture.height - Mathf.RoundToInt(row * cellHeight);
                int bottom = texture.height - Mathf.RoundToInt((row + 1) * cellHeight);
                var rect = new GlyphRect(left, bottom, right - left, top - bottom);
                var metrics = new GlyphMetrics(rect.width, rect.height, 0f, ascent, cellWidth);
                var glyph = new Glyph((uint)(i + 1), metrics, rect, 1f, 0);
                font.glyphTable.Add(glyph);
                font.characterTable.Add(new TMP_Character(Characters[i], font, glyph));
            }

            // The keyboard hyphen uses the same picture as mathematical minus.
            font.characterTable.Add(new TMP_Character('-', font, font.glyphTable[11]));

            // A space advances the cursor without drawing part of the texture.
            var space = new Glyph(33u,
                new GlyphMetrics(0f, 0f, 0f, 0f, cellWidth * 0.5f),
                new GlyphRect(0, 0, 0, 0), 1f, 0);
            font.glyphTable.Add(space);
            font.characterTable.Add(new TMP_Character(' ', font, space));
            font.ReadFontAssetDefinition();

            AssetDatabase.CreateAsset(font, outputPath);
            created = true;
            AssetDatabase.AddObjectToAsset(material, font);
            EditorUtility.SetDirty(font);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
        }
        catch (Exception exception)
        {
            if (created)
            {
                AssetDatabase.DeleteAsset(outputPath);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(font);
            }

            if (material != null && !EditorUtility.IsPersistent(material))
            {
                UnityEngine.Object.DestroyImmediate(material);
            }

            Debug.LogException(exception);
            return;
        }

        Selection.activeObject = font;
        EditorGUIUtility.PingObject(font);
        Debug.Log("Created " + outputPath + ". Assign to Font Asset and enter 123+45=168.", font);
    }

    [MenuItem(MenuPath, true)]
    private static bool CanCreateFont()
    {
        return Selection.activeObject is Texture2D;
    }
}
