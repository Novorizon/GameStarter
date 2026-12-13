using System.Linq;
using UnityEditor;
using UnityEngine;
using YooAsset.Editor;

namespace Game.Editor
{
    /// <summary>配置 PC 登录美术的导入规则，并登记 YooAsset 采集规则。</summary>
    [InitializeOnLoad]
    public static class PcLoginSetup
    {
        private const string LoginRoot = "Assets/Arts/Common/UI/LoginPC";
        private const string BootstrapRoot = "Assets/Resources/Bootstrap/PC";
        private const string LoginPrefabPath = LoginRoot + "/LoginPage.prefab";
        private const string RabbitPrefabPath = "Assets/Arts/Common/Rabbit/Mage/Prefab_Rabbit_Mage.prefab";
        private const string ImportVersion = "GameStarter.PcLogin.v7";
        private const float ArtworkPixelsPerUnit = 300;

        /// <summary>待图片完成导入后应用项目约定。</summary>
        static PcLoginSetup()
        {
            EditorApplication.delayCall += EnsureConfigured;
        }

        /// <summary>允许项目维护者在替换美术后重新应用导入规则和采集配置。</summary>
        [MenuItem("Tools/GameStarter/Configure PC Login UI")]
        public static void EnsureConfigured()
        {
            if (EditorApplication.isCompiling || AssetImporter.GetAtPath(LoginRoot + "/Backgrounds/bg_pc.png") == null)
            {
                EditorApplication.delayCall += EnsureConfigured;
                return;
            }

            ConfigureArtwork();
            ConfigureCollectors();
        }

        /// <summary>设置透明裁剪、Sprite 类型及按钮九宫格边界。</summary>
        private static void ConfigureArtwork()
        {
            ImportSingle(LoginRoot + "/Backgrounds/bg_pc.png");
            ImportSingle(LoginRoot + "/Controls/bottom_scrim.png");
            ImportCropped(LoginRoot + "/Buttons/button_gold.png", new Rect(94, 225, 1984, 276), new Vector4(76, 76, 76, 76));
            ImportCropped(LoginRoot + "/Buttons/button_white.png", new Rect(96, 245, 1980, 234), new Vector4(60, 60, 60, 60));
            ImportCropped(LoginRoot + "/Buttons/button_facebook_blue.png", new Rect(87, 213, 1999, 297), new Vector4(68, 68, 68, 68));
            ImportCropped(LoginRoot + "/Buttons/button_green_gold_outline.png", new Rect(65, 225, 2043, 276), new Vector4(76, 76, 76, 76));
            ImportCropped(LoginRoot + "/Controls/checkbox_frame.png", new Rect(177, 166, 898, 896));
            ImportCropped(LoginRoot + "/Controls/progress_fill.png", new Rect(91, 317, 1990, 91), new Vector4(44, 40, 44, 40));
            ImportCropped(LoginRoot + "/Controls/progress_track.png", new Rect(88, 311, 1996, 103), new Vector4(48, 46, 48, 46));
            ImportCropped(LoginRoot + "/Decor/title_ornament_top.png", new Rect(94, 244, 1986, 238));
            ImportCropped(LoginRoot + "/Decor/title_ornament_bottom.png", new Rect(119, 326, 1938, 72));
            ImportCropped(LoginRoot + "/Icons/icon_account.png", new Rect(239, 193, 761, 873));
            ImportCropped(LoginRoot + "/Icons/icon_apple.png", new Rect(175, 79, 867, 1072));
            ImportCropped(LoginRoot + "/Icons/icon_checkmark.png", new Rect(196, 276, 862, 635));
            ImportCropped(LoginRoot + "/Icons/icon_facebook.png", new Rect(351, 150, 553, 955));
            ImportCropped(LoginRoot + "/Icons/icon_google.png", new Rect(133, 126, 958, 977));
            ImportCropped(LoginRoot + "/Icons/icon_settings.png", new Rect(135, 141, 984, 971));
            ImportCropped(LoginRoot + "/Icons/icon_support.png", new Rect(173, 142, 907, 928));

            ImportSingle(BootstrapRoot + "/bg_pc.png");
            ImportSingle(BootstrapRoot + "/bottom_scrim.png");
            ImportCropped(BootstrapRoot + "/progress_fill.png", new Rect(91, 317, 1990, 91), new Vector4(44, 40, 44, 40));
            ImportCropped(BootstrapRoot + "/progress_track.png", new Rect(88, 311, 1996, 103), new Vector4(48, 46, 48, 46));
            ImportCropped(BootstrapRoot + "/title_ornament_top.png", new Rect(94, 244, 1986, 238));
            ImportCropped(BootstrapRoot + "/title_ornament_bottom.png", new Rect(119, 326, 1938, 72));
        }

        /// <summary>把登录 Prefab 和 Rabbit 模型登记为默认包的独立主资源。</summary>
        private static void ConfigureCollectors()
        {
            var package = AssetBundleCollectorSettingData.Setting.Packages.Single(value => value.PackageName == GameResourceBuild.PackageName);
            bool changed = false;
            if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(LoginPrefabPath)))
            {
                changed |= ResourceCollectorSetup.SetGroup(package, "LoginUI", "ui", LoginPrefabPath, nameof(PackSeparately), nameof(ClientAddressRule));
            }

            if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(RabbitPrefabPath)))
            {
                changed |= ResourceCollectorSetup.SetGroup(package, "RabbitShowcase", "rabbit", RabbitPrefabPath, nameof(PackSeparately),
                    nameof(ClientAddressRule));
            }

            if (changed)
            {
                AssetBundleCollectorSettingData.SaveFile();
            }
        }

        /// <summary>导入使用完整画布的 Sprite。</summary>
        private static void ImportSingle(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer || importer.userData == ImportVersion + ":single")
            {
                return;
            }

            ConfigureTexture(importer);
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spriteBorder = Vector4.zero;
            importer.userData = ImportVersion + ":single";
            importer.SaveAndReimport();
        }

        /// <summary>把单个图形从透明画布中裁成一个 Sprite，并可配置九宫格边界。</summary>
        private static void ImportCropped(string path, Rect rect, Vector4 border = default)
        {
            string marker = ImportVersion + ":" + rect + ":" + border;
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer || importer.userData == marker)
            {
                return;
            }

            ConfigureTexture(importer);
            importer.spriteImportMode = SpriteImportMode.Multiple;
#pragma warning disable 618
            importer.spritesheet = new[]
            {
                new SpriteMetaData
                {
                    name = System.IO.Path.GetFileNameWithoutExtension(path),
                    rect = rect,
                    alignment = (int)SpriteAlignment.Center,
                    pivot = new Vector2(.5f, .5f),
                    border = border
                }
            };
#pragma warning restore 618
            importer.userData = marker;
            importer.SaveAndReimport();
        }

        /// <summary>应用 UI 图片共用的纹理设置。</summary>
        private static void ConfigureTexture(TextureImporter importer)
        {
            importer.textureType = TextureImporterType.Sprite;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.spritePixelsPerUnit = ArtworkPixelsPerUnit;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
