using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Game.HotUpdate.Camp;
using Game.HotUpdate.TowerDefense.Presentation;
using Game.Resource;
using TMPro;
using UnityEngine;
using GameLog = Game.Framework.Logger;

namespace Game.HotUpdate.Client
{
    public sealed class ClientArt : IDisposable
    {
        private readonly List<UnityEngine.Object> assets = new List<UnityEngine.Object>();
        private readonly List<TMP_FontAsset> runtimeFonts = new List<TMP_FontAsset>();
        private readonly Dictionary<TravelerAppearance, Sprite> portraits = new Dictionary<TravelerAppearance, Sprite>();
        private Sprite[] campSprites;
        private Sprite[] expeditionIcons;
        public TMP_FontAsset Font { get; private set; }
        internal TMP_FontAsset CampFont { get; private set; }
        internal TMP_FontAsset ExpeditionNumberFont { get; private set; }
        internal Texture2D ExpeditionBackdrop { get; private set; }
        internal Texture2D ExpeditionBanner { get; private set; }
        public Sprite Panel { get; private set; }
        public Texture2D Atlas { get; private set; }
        public Texture2D Background { get; private set; }
        public Sprite CampMap { get; private set; }
        public Material WorldLit { get; private set; }
        public Material WorldSprite { get; private set; }
        public string ArrivalScript { get; private set; }
        public string OutpostScript { get; private set; }
        internal CampaignStory Campaign { get; private set; }
        public string Title { get; private set; }

        public Sprite Portrait(TravelerAppearance appearance)
        {
            return portraits.TryGetValue(appearance, out var portrait) ? portrait : portraits[TravelerAppearance.Forest];
        }

        public bool HasPortrait(TravelerAppearance appearance) => portraits.ContainsKey(appearance);

        internal Sprite CampSprite(CampPiece piece) => campSprites?[(int)piece];

        internal Sprite ExpeditionIcon(ExpeditionGlyph glyph) => expeditionIcons?[(int)glyph];

        public static async Task<ClientArt> LoadAsync(cfg.ClientTheme theme, CancellationToken token)
        {
            var art = new ClientArt { Title = theme.Title };
            try
            {
                art.Font = await art.LoadFont(theme.Font, token);
                art.Panel = await art.Load<Sprite>(theme.Panel, token);
                if (ResourceManager.IsValid("Common/UI/CampHud"))
                {
                    art.campSprites = CampUI.SliceSkin(await art.Load<Texture2D>("Common/UI/CampHud", token));
                }

                if (ResourceManager.IsValid(TowerDefensePrototypeView.HudFontAddress))
                {
                    art.CampFont = await art.LoadFont(TowerDefensePrototypeView.HudFontAddress, token, minimumSamplingSize: 64);
                }

                if (ResourceManager.IsValid("Common/Fonts/BattleHudBold"))
                {
                    art.ExpeditionNumberFont = await art.LoadFont("Common/Fonts/BattleHudBold", token);
                }
                art.ExpeditionBackdrop = await art.LoadOptional<Texture2D>("Common/UI/ExpeditionBackdrop", token);
                art.ExpeditionBanner = await art.LoadOptional<Texture2D>("Common/UI/ExpeditionBanner", token);
                art.expeditionIcons = ExpeditionChrome.SliceIcons(await art.LoadOptional<Texture2D>("Common/UI/ExpeditionGlyphs", token));
                art.portraits.Add(TravelerAppearance.Forest, await art.Load<Sprite>(theme.Avatar, token));
                await art.LoadPortraitIfAvailable(TravelerAppearance.Shore, "Common/UI/AvatarShore", token);
                await art.LoadPortraitIfAvailable(TravelerAppearance.Ember, "Common/UI/AvatarEmber", token);
                art.Atlas = await art.Load<Texture2D>(theme.Icons, token);
                art.CampMap = await art.Load<Sprite>(theme.CampMap, token);
                art.ArrivalScript = (await art.Load<TextAsset>("Camp/Story/Arrival", token)).text;
                art.OutpostScript = (await art.Load<TextAsset>("Camp/Story/Outpost", token)).text;
                art.Campaign = CampaignStory.Load((await art.Load<TextAsset>("Camp/Story/TideCampaign", token)).text);
                art.WorldLit = await art.Load<Material>("Common/Rendering/WorldLit", token);
                art.WorldSprite = await art.Load<Material>("Common/Rendering/WorldSprite", token);
                var picture = await art.Load<TextAsset>(theme.Background, token);
                var layout = await art.Load<TextAsset>(theme.StartupLayout, token);
                token.ThrowIfCancellationRequested();
                art.Background = StartupArtwork.CreateTexture(picture.bytes);
                StartupArtwork.CacheTheme(picture.bytes, layout.text);
                return art;
            }
            catch (OperationCanceledException)
            {
                art.Dispose();
                return null;
            }
            catch (Exception error)
            {
                art.Dispose();
                GameLog.Exception(error);
                return null;
            }
        }

        private async Task LoadPortraitIfAvailable(TravelerAppearance appearance, string location, CancellationToken token)
        {
            if (ResourceManager.IsValid(location))
            {
                portraits.Add(appearance, await Load<Sprite>(location, token));
            }
        }

        private async Task<T> Load<T>(string location, CancellationToken token) where T : UnityEngine.Object
        {
            var asset = await ResourceManager.LoadAssetAsync<T>(location, token);
            if (asset != null)
            {
                assets.Add(asset);
            }

            return asset;
        }

        private async Task<T> LoadOptional<T>(string location, CancellationToken token) where T : UnityEngine.Object
        {
            return ResourceManager.IsValid(location) ? await Load<T>(location, token) : null;
        }

        private async Task<TMP_FontAsset> LoadFont(string location, CancellationToken token, int minimumSamplingSize = 0)
        {
            var source = await Load<TMP_FontAsset>(location, token);
            if (source.sourceFontFile == null)
            {
                return source;
            }

            // Dynamic glyphs belong to the running UI. Use a fresh atlas so importing a font asset cannot invalidate the open page.
            int samplingSize = Mathf.Max(source.faceInfo.pointSize, minimumSamplingSize);
            int padding = Mathf.CeilToInt(source.atlasPadding * samplingSize / (float)source.faceInfo.pointSize);
            int minimumAtlasSize = minimumSamplingSize > source.faceInfo.pointSize ? 1024 : 0;
            var font = TMP_FontAsset.CreateFontAsset(
                source.sourceFontFile,
                samplingSize,
                padding,
                source.atlasRenderMode,
                Mathf.Max(source.atlasWidth, minimumAtlasSize),
                Mathf.Max(source.atlasHeight, minimumAtlasSize));
            if (font == null)
            {
                throw new InvalidOperationException("Could not create a runtime UI font for " + location);
            }

            font.name = source.name + " (runtime)";
            if (Font != null)
            {
                font.fallbackFontAssetTable = new List<TMP_FontAsset> { Font };
            }

            runtimeFonts.Add(font);
            return font;
        }

        public void Dispose()
        {
            DestroySprites(campSprites);
            DestroySprites(expeditionIcons);
            campSprites = null;
            expeditionIcons = null;

            if (Background != null)
            {
                UnityEngine.Object.Destroy(Background);
                Background = null;
            }

            foreach (var font in runtimeFonts)
            {
                foreach (var texture in font.atlasTextures)
                {
                    UnityEngine.Object.Destroy(texture);
                }

                UnityEngine.Object.Destroy(font.material);
                UnityEngine.Object.Destroy(font);
            }

            runtimeFonts.Clear();
            foreach (var asset in assets)
            {
                ResourceManager.Release(asset);
            }

            assets.Clear();
        }

        private static void DestroySprites(Sprite[] sprites)
        {
            if (sprites == null)
            {
                return;
            }

            foreach (var sprite in sprites)
            {
                UnityEngine.Object.Destroy(sprite);
            }
        }
    }
}
