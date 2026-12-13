using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Game.Framework.Story;
using Game.HotUpdate.Camp;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using GameLog = Game.Framework.Logger;

namespace Game.HotUpdate.Client
{
    /// <summary>海岛大厅 UI；建设规则、任务和故事推进由各自模块负责。</summary>
    public sealed partial class PlayerHubView : MonoBehaviour
    {
        private ClientFlow owner;
        private CampSceneView scene;
        private CampMissionView missions;
        private CampArrivalView arrival;
        private CampArrivalView outpostBriefing;
        private PlayerProfileView archive;
        private ExpeditionView preparation;
        private RectTransform safe;
        private RectTransform profileDock;
        private RectTransform profilePrompt;
        private RectTransform resourcesDock;
        private RectTransform mailButton;
        private RectTransform systemButton;
        private RectTransform campStatus;
        private RectTransform nextAction;
        private RectTransform sideDock;
        private TMP_Text profileName;
        private TMP_Text profileLevel;
        private Image profileAvatar;
        private GameObject profileSetupPrompt;
        private TMP_Text wood;
        private TMP_Text stone;
        private TMP_Text missionCount;
        private TMP_Text campLevel;
        private string campUpgradeSummary;
        private TMP_Text nextTitle;
        private TMP_Text nextHint;
        private Image nextIcon;
        private GameObject noticePlate;
        private TMP_Text notice;
        private float noticeUntil;
        private Button upgrade;
        private Button expedition;
        private Button arrivalRetry;
        private Button campaignAction;
        private Rect previousSafeArea;
        private Vector2Int previousScreen;
        private bool previousArrival;
        private bool previousStoryPlaying;
        private int previousLevel;
        private bool stopping;
        private CampProgress Camp => owner.Journey.Camp;

        public CampSceneView Scene => scene;
        public bool ArrivalPlaying => arrival != null && arrival.Playing;
        private bool StoryPlaying => ArrivalPlaying || owner.CampStoryInProgress;

        public static PlayerHubView Create(ClientFlow owner, Transform parent)
        {
            var root = new GameObject("IslandCampHall");
            root.transform.SetParent(parent, false);
            var view = root.AddComponent<PlayerHubView>();
            view.owner = owner;
            view.scene = CampSceneView.Create(root.transform, owner.Art);
            view.CreateInterface();
            view.scene.Selected = view.SelectCamp;
            view.scene.WaterSelected = view.SelectWaterPoint;
            view.Refresh();
            return view;
        }

        private void CreateInterface()
        {
            var ui = new CampUI(owner.Art);
            var hud = new GameObject("CampHUD", typeof(RectTransform));
            hud.transform.SetParent(transform, false);
            var canvas = hud.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;
            canvas.sortingOrder = 100;
            var scaler = hud.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            hud.AddComponent<GraphicRaycaster>();
            safe = CampUI.Area("SafeArea", hud.transform, 0, 0, 1, 1);
            CreateProfileDock(ui);
            CreateResourceDock(ui);
            CreateCampStatus(ui);
            CreateNextAction(ui);
            CreateSideDock(ui);
            var toast = ui.Panel("CampNoticePlate", safe, .343f, .038f, .729f, .113f, CampPiece.Card);
            toast.GetComponent<Image>().raycastTarget = false;
            noticePlate = toast.gameObject;
            notice = ui.Text("CampNotice", toast, .065f, .13f, .935f, .87f, 22, "", CampUI.Cream);
            notice.alignment = TextAlignmentOptions.Center;
            noticePlate.SetActive(false);
            missions = new CampMissionView(safe, owner.Art, owner.Journey, ClaimTask);
            archive = new PlayerProfileView(safe, owner.Art, owner.Journey, owner.RefreshServer, Refresh);
            preparation = new ExpeditionView(safe, owner);
            CreateHubPanels(ui);
            arrival = CampArrivalView.Create(safe, owner.Art, owner.Art.ArrivalScript, "Arrival", "从这里开始", "跳过序章");
            outpostBriefing = CampArrivalView.Create(safe, owner.Art, owner.Art.OutpostScript, "Outpost", "了解哨站", "跳过对白");
        }

        private void CreateProfileDock(CampUI ui)
        {
            var card = ui.Panel("PlayerProfile", safe, 0, .90f, .194f, 1);
            profileDock = card;
            CampUI.BindButton(card, OpenProfile);
            profileAvatar = CampUI.Area("Avatar", card, .046f, .153f, .251f, .882f).gameObject.AddComponent<Image>();
            profileAvatar.preserveAspect = true;
            profileAvatar.raycastTarget = false;
            profileName = ui.Text("Profile", card, .274f, .43f, .737f, .84f, 31, "", CampUI.Cream, bold: true);
            profileName.richText = false;
            profileName.enableWordWrapping = false;
            profileName.overflowMode = TextOverflowModes.Ellipsis;
            ui.Text("ProfileCaption", card, .275f, .16f, .737f, .43f, 20, "旅人档案", CampUI.Muted);
            var rank = ui.Panel("TravelerLevelChip", card, .747f, .477f, .945f, .834f, CampPiece.Badge);
            rank.GetComponent<Image>().raycastTarget = false;
            profileLevel = ui.Text("TravelerLevel", rank, .07f, .10f, .93f, .90f, 22, "", CampUI.Mint, bold: true);
            profileLevel.alignment = TextAlignmentOptions.Center;
            var prompt = CampUI.Area("TravelerSetupPrompt", safe, 0, .755f, .194f, .819f);
            profilePrompt = prompt;
            profileSetupPrompt = prompt.gameObject;
            ui.ActionButton("SetupTraveler", prompt, 0, 0, .53f, 1, "设定旅人", OpenProfile, CampPiece.Primary);
            ui.ActionButton("SkipTravelerSetup", prompt, .55f, 0, 1, 1, "稍后再说", () => profileSetupPrompt.SetActive(false));
            profileSetupPrompt.SetActive(false);
        }

        private void CreateResourceDock(CampUI ui)
        {
            var dock = ui.Panel("CampMaterials", safe, .797f, .90f, 1, 1);
            resourcesDock = dock;
            wood = ResourceValue(ui, dock, CampPiece.Wood, "木材", .053f, .49f, CampUI.Gold);
            stone = ResourceValue(ui, dock, CampPiece.Stone, "石料", .531f, .97f, CampUI.Mint);
            CampUI.Divider(dock, .503f, .19f, .509f, .81f);
            mailButton = CreateUtilityButton(ui, "OpenMail", CampPiece.Mail, OpenMail);
            systemButton = CreateUtilityButton(ui, "OpenSystem", CampPiece.Settings, OpenSystem);
        }

        private static TMP_Text ResourceValue(CampUI ui, Transform parent, CampPiece icon, string title, float left, float right, Color tint)
        {
            var block = CampUI.Area(title, parent, left, .13f, right, .87f);
            ui.Glyph(icon, block, .035f, .17f, .37f, .83f, tint);
            ui.Text("Caption", block, .42f, .58f, .985f, .95f, 19, title, CampUI.Muted);
            var value = ui.Text("Value", block, .42f, .06f, .985f, .59f, 32, "", CampUI.Cream, bold: true);
            value.enableWordWrapping = false;
            value.overflowMode = TextOverflowModes.Ellipsis;
            return value;
        }

        private void CreateCampStatus(CampUI ui)
        {
            var card = ui.Panel("CampConstruction", safe, 0, .822f, .162f, .889f, CampPiece.Card);
            campStatus = card;
            card.GetComponent<Image>().raycastTarget = false;
            ui.Glyph(CampPiece.Shelter, card, .056f, .25f, .207f, .75f, CampUI.Mint);
            ui.Text("CampTitle", card, .216f, .21f, .655f, .79f, 22, "潮汐营地", CampUI.Cream, bold: true);
            var rank = ui.Panel("CampLevelChip", card, .674f, .245f, .929f, .755f, CampPiece.Badge);
            rank.GetComponent<Image>().raycastTarget = false;
            campLevel = ui.Text("CampLevel", rank, .08f, .12f, .92f, .88f, 22, "", CampUI.Mint, bold: true);
            campLevel.alignment = TextAlignmentOptions.Center;
        }

        private void CreateNextAction(CampUI ui)
        {
            var card = ui.Panel("ExpeditionInfo", safe, .768f, .308f, 1, .5f);
            nextAction = card;
            nextIcon = ui.Glyph(CampPiece.Compass, card, .059f, .755f, .158f, .944f, CampUI.Gold);
            ui.Text("NextCaption", card, .172f, .76f, .93f, .932f, 20, "下一步", CampUI.Muted, bold: true);
            nextTitle = ui.Text("Destination", card, .07f, .543f, .944f, .765f, 30, "", CampUI.Cream, bold: true);
            nextHint = ui.Text("Supplies", card, .073f, .398f, .944f, .54f, 19, "", CampUI.Muted);
            upgrade = ui.ActionButton(
                "UpgradeCamp",
                card,
                .053f,
                .04f,
                .947f,
                .392f,
                "打开建造",
                OpenConstructionOrBriefing,
                CampPiece.Primary,
                CampPiece.Shelter);
            arrivalRetry = ui.ActionButton("RetryArrival", card, .053f, .061f, .947f, .392f, "重试序章", owner.RetryArrival, CampPiece.Primary, CampPiece.Compass);
            campaignAction = ui.ActionButton("ContinueCampaign", card, .053f, .061f, .947f, .392f, "继续剧情", owner.ContinueCampaign, CampPiece.Primary, CampPiece.Journal);
        }

        private static float HudFramePadding(RectTransform rect)
        {
            // The opaque rim starts 11 pixels inside the CampHud nine-slice tiles.
            var frame = rect.GetComponent<CampFrame>();
            return frame.sprite != null && frame.sprite.rect.width == 128 && frame.sprite.rect.height == 128
                ? 11 / (frame.pixelsPerUnit * frame.pixelsPerUnitMultiplier)
                : 0;
        }

        private void LayoutHud()
        {
            float buttonSize = safe.rect.height * .10f;
            mailButton.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, buttonSize);
            systemButton.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, buttonSize);
            sideDock.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Min(720, safe.rect.height * .72f));
            Canvas.ForceUpdateCanvases();
            foreach (var frame in safe.GetComponentsInChildren<CampFrame>(true))
            {
                frame.FitBorder();
            }

            float profilePadding = HudFramePadding(profileDock);
            float campPadding = HudFramePadding(campStatus);
            float actionPadding = HudFramePadding(nextAction);
            float utilityPadding = HudFramePadding(systemButton);
            float dockPadding = HudFramePadding(resourcesDock);
            float utilityStride = buttonSize - 2 * utilityPadding + 8;
            const float profileEdgeInset = 5;
            profileDock.anchoredPosition = new Vector2(profileEdgeInset - profilePadding, profilePadding - profileEdgeInset);
            profilePrompt.anchoredPosition = new Vector2(profileEdgeInset, 0);
            campStatus.anchoredPosition = new Vector2(profileEdgeInset - campPadding, 0);
            systemButton.anchoredPosition = new Vector2(utilityPadding, utilityPadding);
            mailButton.anchoredPosition = new Vector2(utilityPadding - utilityStride, utilityPadding);
            resourcesDock.anchoredPosition = new Vector2(dockPadding - 2 * utilityStride, dockPadding);
            float sidePadding = HudFramePadding((RectTransform)sideDock.GetChild(0));
            sideDock.anchoredPosition = new Vector2(sidePadding, 0);
            int shortcutCount = sideDock.childCount;
            float overlap = Mathf.Max(0, 2 * sidePadding - 2);
            float shortcutStride = sideDock.rect.height / shortcutCount - overlap;
            float shortcutBottom = -sideDock.rect.height * .5f + (shortcutCount - 1) * .5f * overlap + sidePadding;
            float actionTop = shortcutBottom + shortcutStride - 8;
            nextAction.anchoredPosition = new Vector2(actionPadding, actionTop + actionPadding);
            for (int i = 0; i < shortcutCount; i++)
            {
                var shortcut = (RectTransform)sideDock.GetChild(i);
                shortcut.anchoredPosition = new Vector2(0, (i - (shortcutCount - 1) * .5f) * overlap);
                shortcut.GetComponent<CampFrame>().raycastPadding = new Vector4(0, sidePadding, 0, sidePadding);
            }
        }

        public async Task PlayCampStoryAsync(bool outpost, CancellationToken token)
        {
            CloseHubPanel();
            if (outpost)
            {
                profileSetupPrompt.SetActive(false);
            }

            var result = await (outpost ? outpostBriefing : arrival).PlayAsync(token);
            token.ThrowIfCancellationRequested();
            if (result.Status == StoryStatus.Completed || result.Status == StoryStatus.Skipped)
            {
                if (outpost)
                {
                    Camp.CompleteOutpostBriefing();
                    ShowError("已解锁出征，可以前往林间哨站。");
                }
                else
                {
                    bool firstArrival = Camp.CompleteArrival();
                    profileSetupPrompt.SetActive(firstArrival && !Camp.ExpeditionUnlocked);
                    ShowError(Camp.ExpeditionUnlocked ? "欢迎回到潮汐营地。" : "篝火已点起，临时帐篷和补给箱已就位。");
                }
            }
            else if (result.Status == StoryStatus.Failed)
            {
                throw result.Error ?? new InvalidOperationException("Camp story failed.");
            }

            Refresh();
        }

        private void OpenProfile()
        {
            CloseHubPanel();
            missions.Hide();
            bool firstSetup = profileSetupPrompt.activeSelf;
            profileSetupPrompt.SetActive(false);
            archive.Show(firstSetup);
        }

        private void OpenMissions()
        {
            archive.Hide();
            missions.Show();
        }

        private void OpenExpedition()
        {
            CloseHubPanel();
            missions.Hide();
            archive.Hide();
            preparation.Show();
        }

        private void ClaimTask(int id)
        {
            try
            {
                ShowError(Camp.Claim(id) ? "补给已收好。" : "当前任务还不能领取。");
                Refresh();
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                ShowError("领取进度未能保存，请稍后重试。");
                GameLog.Warn("Camp save failed: " + error.Message);
            }
        }

        private void SelectCamp()
        {
            ShowError(campUpgradeSummary);
        }

        private void SelectWaterPoint()
        {
            if (owner.Journey.StoryStep == CampaignStep.WaterPoint)
            {
                owner.ContinueCampaign();
            }
        }

        public void Refresh()
        {
            var journey = owner.Journey;
            profileAvatar.sprite = owner.Art.Portrait(journey.Appearance);
            profileName.text = journey.Nickname;
            profileLevel.text = "Lv." + journey.Level.Id;
            wood.text = Camp.Wood.ToString();
            stone.text = Camp.Stone.ToString();
            bool arrived = Camp.ArrivalSeen;
            bool unlocked = Camp.ExpeditionUnlocked;
            campStatus.gameObject.SetActive(arrived);
            campLevel.text = "Lv." + Camp.Level.Id;
            var next = Camp.NextLevel;
            campUpgradeSummary = !arrived ? "序章 · 在空地搭起帐篷"
                : Camp.Level.Id == 1 ? "下一阶段　工作台与围栏"
                : next == null ? "营地已满级" : "下一级 " + next.Name + " · 胜利 " + journey.Victories + "/" + next.RequiredVictories;
            RefreshHubPanels();
            RefreshNextAction(arrived, unlocked);
            int ready = Camp.Tasks.Count(task => !Camp.Claimed(task.Id) && Camp.Progress(task) >= task.Target);
            missionCount.text = ready.ToString();
            missionCount.transform.parent.gameObject.SetActive(ready > 0);
            missions.Refresh();
            archive.Refresh();
            preparation.Refresh();
            scene.Refresh(Camp);
            previousLevel = Camp.Level.Id;
            previousArrival = Camp.ArrivalSeen;
            previousStoryPlaying = StoryPlaying;
        }

        private void RefreshNextAction(bool arrived, bool unlocked)
        {
            bool building = arrived && Camp.Level.Id == 1;
            var story = unlocked ? owner.Art.Campaign.Scene(owner.Journey) : null;
            bool canOpenExpedition = unlocked && story == null;
            nextAction.gameObject.SetActive(!canOpenExpedition);
            expedition.gameObject.SetActive(canOpenExpedition);
            expedition.interactable = !owner.Entering && !StoryPlaying && owner.CanSelectStage(owner.Stage.Id);
            if (canOpenExpedition)
            {
                return;
            }

            if (story != null)
            {
                nextTitle.text = story.dialogue.title;
                nextHint.text = story.hint;
            }
            else
            {
                nextTitle.text = !arrived ? "在海岛安顿" : building ? "布置营地" : "林间信号";
                nextHint.text = !arrived ? "从海滩前往空地" : building ? "搭好工作台和围栏" : "查明林道深处的警钟";
            }

            var icon = !arrived ? CampPiece.Lock : story != null ? CampPiece.Journal : building ? CampPiece.Shelter : CampPiece.Compass;
            nextIcon.sprite = owner.Art.CampSprite(icon);
            nextIcon.enabled = nextIcon.sprite != null;
            upgrade.gameObject.SetActive(arrived && !unlocked);
            upgrade.interactable = arrived && !unlocked && !StoryPlaying;
            upgrade.GetComponentInChildren<TMP_Text>(true).text = building ? "打开建造" : "查看哨站消息";
            campaignAction.gameObject.SetActive(story != null);
            if (story != null)
            {
                campaignAction.interactable = !StoryPlaying;
                campaignAction.GetComponentInChildren<TMP_Text>(true).text = story.action;
            }

            arrivalRetry.gameObject.SetActive(!arrived && !ArrivalPlaying);
        }

        public void ShowError(string message)
        {
            notice.text = message;
            noticePlate.SetActive(!string.IsNullOrWhiteSpace(message));
            noticePlate.transform.SetAsLastSibling();
            noticeUntil = Time.unscaledTime + 5;
        }

        public void SetServerStatus(string status, bool canRefresh)
        {
            archive.SetServerRefreshAvailable(canRefresh);
            if (archive.Visible)
            {
                ShowError(status);
            }
        }

        private void Update()
        {
            if (stopping || owner == null)
            {
                return;
            }

            if (previousLevel != Camp.Level.Id || previousArrival != Camp.ArrivalSeen || previousStoryPlaying != StoryPlaying)
            {
                Refresh();
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (preparation.Visible)
                {
                    preparation.Hide();
                }
                else if (archive.Visible)
                {
                    archive.CloseTop();
                }
                else if (missions.Visible)
                {
                    missions.Hide();
                }
                else
                {
                    CloseHubPanel();
                }
            }

            if (noticePlate.activeSelf && Time.unscaledTime >= noticeUntil)
            {
                noticePlate.SetActive(false);
            }

            var screen = new Vector2Int(Screen.width, Screen.height);
            if ((previousScreen != screen || previousSafeArea != Screen.safeArea) && screen.x > 0 && screen.y > 0)
            {
                previousScreen = screen;
                previousSafeArea = Screen.safeArea;
                safe.anchorMin = new Vector2(previousSafeArea.xMin / screen.x, previousSafeArea.yMin / screen.y);
                safe.anchorMax = new Vector2(previousSafeArea.xMax / screen.x, previousSafeArea.yMax / screen.y);
                LayoutHud();
            }
        }

        public void Stop()
        {
            stopping = true;
            preparation?.ReleaseMapPreview();
            SaveSystemSettings();
            arrival?.Dispose();
            outpostBriefing?.Dispose();
            campaignDialogue?.Dispose();
        }

        private void OnDestroy()
        {
            Stop();
        }
    }
}
