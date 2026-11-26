using System;
using System.IO;
using Game.Framework.Audio;
using Game.HotUpdate.Camp;
using TMPro;
using UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.HotUpdate.Client
{
    public sealed partial class PlayerHubView
    {
        private RectTransform openHubPanel;
        private RectTransform backpackOverlay;
        private RectTransform buildOverlay;
        private RectTransform mailOverlay;
        private RectTransform systemOverlay;
        private TMP_Text inventoryWood;
        private TMP_Text inventoryStone;
        private TMP_Text buildingStatus;
        private TMP_Text buildingDetails;
        private UIVirtualList buildingList;
        private int selectedBuilding = -1;
        private static readonly (string Name, string Location, CampPiece Icon, int Level)[] Buildings =
        {
            ("帐篷", "生活区中央 · 居住", CampPiece.Tent, 1),
            ("篝火", "帐篷前 · 照明与取暖", CampPiece.FirePit, 1),
            ("工作台", "帐篷右侧 · 工具整备", CampPiece.Workbench, 2),
            ("围栏", "生活区外沿 · 围合庭院", CampPiece.CampFence, 2),
            ("石砌庭院", "帐篷周围 · 铺设庭院", CampPiece.Paving, 3),
            ("吊床", "帐篷左侧树间 · 休息", CampPiece.Hammock, 0),
            ("补给箱", "生活区前角 · 存放补给", CampPiece.SupplyChest, 1),
            ("农田", "右侧溪边 · 种植作物", CampPiece.CropPlot, 3),
            ("取水点", "农田前方 · 取水", CampPiece.WaterWell, 3),
            ("养鸡场", "农田后方靠溪 · 饲养鸡群", CampPiece.ChickenCoop, 0),
            ("羊栏", "农田后方 · 饲养羊群", CampPiece.SheepPen, 0),
            ("柴棚", "篝火左前方 · 堆放木柴", CampPiece.Woodshed, 0)
        };
        private Button buildAction;
        private TMP_Text mailText;
        private Slider masterVolume;
        private TMP_Text volumePercent;
        private bool volumeChanged;

        private void CreateSideDock(CampUI ui)
        {
            var dock = CampUI.Area("CampShortcuts", safe, 1, .5f, 1, .5f);
            dock.pivot = new Vector2(1, .5f);
            dock.sizeDelta = new Vector2(136, 720);
            sideDock = dock;
            CreateSideButton(ui, dock, "OpenBackpack", "背包", CampPiece.Backpack, 0, () => ShowHubPanel(backpackOverlay));
            CreateSideButton(ui, dock, "OpenConstruction", "建造", CampPiece.Build, 1, OpenConstruction);
            CreateSideButton(ui, dock, "OpenResearch", "科研", CampPiece.Research, 2, () => ShowError("科研功能暂未开放。"));
            CreateSideButton(ui, dock, "OpenFriends", "好友", CampPiece.Friends, 3, () => ShowError("好友功能暂未开放。"));
            var tasks = CreateSideButton(ui, dock, "OpenCampMissions", "任务", CampPiece.Journal, 4, OpenMissions);
            expedition = CreateSideButton(ui, dock, "EnterTowerDefense", "出征", CampPiece.Flag, 5, OpenExpedition).GetComponent<Button>();

            var badge = ui.Panel("UnclaimedTasks", tasks, .69f, .67f, .9f, .87f, CampPiece.Badge);
            badge.GetComponent<Image>().raycastTarget = false;
            missionCount = ui.Text("Count", badge, .08f, .06f, .92f, .94f, 14, "", CampUI.Gold, bold: true);
            missionCount.alignment = TextAlignmentOptions.Center;
        }

        private static RectTransform CreateSideButton(CampUI ui, Transform dock, string name, string caption, CampPiece icon, int row, Action action)
        {
            const float rowHeight = 1f / 6;
            float top = 1 - row * rowHeight;
            var button = ui.Panel(name, dock, 0, top - rowHeight, 1, top, CampPiece.Card);
            CampUI.BindButton(button, action);
            ui.Glyph(icon, button, .30f, .45f, .70f, .83f, CampUI.Gold);
            var label = ui.Text("Caption", button, .16f, .16f, .84f, .41f, 24, caption, CampUI.Cream);
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            return button;
        }

        private RectTransform CreateUtilityButton(CampUI ui, string name, CampPiece icon, Action action)
        {
            var button = ui.Panel(name, safe, 1, .90f, 1, 1, CampPiece.Control);
            button.pivot = new Vector2(1, .5f);
            CampUI.BindButton(button, action);
            var glyph = ui.Glyph(icon, button, .17f, .17f, .83f, .83f, CampUI.Gold);
            if (glyph.sprite == null)
            {
                string caption = icon == CampPiece.Mail ? "邮件" : "系统";
                ui.Text("Caption", button, .08f, .14f, .92f, .86f, 22, caption, CampUI.Cream, bold: true).alignment = TextAlignmentOptions.Center;
            }

            return button;
        }

        private RectTransform CreateHubPanel(CampUI ui, string name, string title, CampPiece icon, float width, float height, out RectTransform overlay)
        {
            overlay = CampUI.Overlay(name, safe, rightClickBack: CloseHubPanel);
            var panel = ui.Panel("Panel", overlay, .5f - width / 2, .5f - height / 2, .5f + width / 2, .5f + height / 2);
            float header = Mathf.Min(.24f, .103f / height);
            ui.Glyph(icon, panel, .052f, 1 - header, .128f, .96f, CampUI.Gold);
            ui.Text("Title", panel, .15f, 1 - header, .735f, .96f, CampUI.TitleSize, title, CampUI.Cream, bold: true);
            ui.ActionButton("Close", panel, .77f, 1 - header - .009f, .948f, .975f, "关闭", CloseHubPanel);
            CampUI.Divider(panel, .05f, 1 - header - .018f, .95f, 1 - header - .014f);
            overlay.gameObject.SetActive(false);
            return panel;
        }

        private void CreateHubPanels(CampUI ui)
        {
            var backpack = CreateHubPanel(ui, "CampBackpack", "背包", CampPiece.Backpack, .34f, .32f, out backpackOverlay);
            var supplies = ui.Panel("Materials", backpack, .052f, .14f, .948f, .65f, CampPiece.Card);
            inventoryWood = ResourceValue(ui, supplies, CampPiece.Wood, "木材", .04f, .46f, CampUI.Gold);
            inventoryStone = ResourceValue(ui, supplies, CampPiece.Stone, "石料", .54f, .96f, CampUI.Mint);
            CampUI.Divider(supplies, .498f, .17f, .502f, .83f);

            CreateConstructionPanel(ui);

            var mail = CreateHubPanel(ui, "CampMail", "邮件", CampPiece.Mail, .43f, .46f, out mailOverlay);
            mailText = ui.Text("Inbox", mail, .065f, .095f, .935f, .737f, CampUI.BodySize, "", CampUI.Cream);
            mailText.richText = false;
            mailText.alignment = TextAlignmentOptions.Midline;

            var system = CreateHubPanel(ui, "CampSystem", "系统", CampPiece.Settings, .34f, .32f, out systemOverlay);
            CreateSystemVolume(ui, system);
        }

        private void CreateConstructionPanel(CampUI ui)
        {
            buildOverlay = CampUI.Overlay("CampBuild", safe, opacity: 0, rightClickBack: CloseHubPanel);
            var panel = ui.Panel("ConstructionTray", buildOverlay, .065f, 0, .935f, .323f);
            ui.Glyph(CampPiece.Build, panel, .028f, .792f, .06f, .957f, CampUI.Gold);
            ui.Text("Title", panel, .065f, .79f, .152f, .96f, CampUI.TitleSize, "建造", CampUI.Cream, bold: true);
            buildingStatus = ui.Text("CampStage", panel, .163f, .79f, .58f, .96f, CampUI.DetailSize, "", CampUI.Mint, bold: true);
            buildAction = ui.ActionButton(
                "PrepareConstruction",
                panel,
                .804f,
                .022f,
                .976f,
                .178f,
                "确认建造",
                PrepareFromBuild,
                CampPiece.Primary);
            ui.ActionButton("Close", panel, .87f, .757f, .976f, .978f, "关闭", CloseHubPanel);
            CampUI.Divider(panel, .028f, .742f, .972f, .746f);
            buildingDetails = ui.Text("FacilityDetails", panel, .036f, .039f, .789f, .18f, CampUI.BodySize, "", CampUI.Cream);

            var content = CampUI.ScrollList("ConstructionCatalog", panel, .028f, .186f, .972f, .74f, 0, horizontal: true);
            var scroll = content.parent.GetComponent<ScrollRect>();
            scroll.scrollSensitivity = 90;
            buildingList = scroll.gameObject.AddComponent<UIVirtualList>();
            var cell = CampUI.Area("FacilityCell", panel, 0, 0, 0, 0);
            var tile = ui.Panel("Facility", cell, 0, .09f, 1, 1, CampPiece.Card);
            var glyph = ui.Glyph(CampPiece.Tent, tile, .16f, .38f, .84f, .925f, Color.white);
            glyph.name = "FacilityIcon";
            var title = ui.Text("FacilityName", tile, .08f, .235f, .92f, .438f, CampUI.BodySize, "", CampUI.Cream, bold: true);
            title.alignment = TextAlignmentOptions.Center;
            title.enableWordWrapping = false;
            var state = ui.Text("FacilityStatus", tile, .08f, .092f, .92f, .255f, CampUI.DetailSize, "", CampUI.Mint);
            state.alignment = TextAlignmentOptions.Center;
            state.enableWordWrapping = false;
            CampUI.BindButton(tile, () => { });
            cell.gameObject.SetActive(false);
            buildOverlay.gameObject.SetActive(false);
            buildingList.Configure(scroll, cell.gameObject, 176, horizontal: true, spacing: 2);
            buildingList.SetItemCount(Buildings.Length, BindBuilding);

            void BindBuilding(GameObject item, int index)
            {
                var (name, location, icon, level) = Buildings[index];
                if (icon == CampPiece.Tent && Camp.Level.Id >= 4)
                {
                    name = "小屋";
                    icon = CampPiece.Cabin;
                }

                bool built = level > 0 && Camp.ArrivalSeen && Camp.Level.Id >= level;
                bool canBuild = CanBuildFacility(index);
                item.name = icon.ToString() + "Facility";
                var surface = item.transform.GetChild(0);
                ui.Style(surface.GetComponent<Image>(), selectedBuilding == index ? CampPiece.Selected : CampPiece.Card);
                var image = surface.Find("FacilityIcon").GetComponent<Image>();
                image.sprite = owner.Art.CampSprite(icon);
                image.enabled = image.sprite != null;
                surface.Find("FacilityName").GetComponent<TMP_Text>().text = name;
                var status = surface.Find("FacilityStatus").GetComponent<TMP_Text>();
                status.text = level == 0 ? "规划中" : built ? "已建成" : canBuild ? "可建造" : level == 1 ? "抵达后解锁" : "营地 Lv." + level;
                status.color = canBuild ? CampUI.Gold : built ? CampUI.Mint : CampUI.Muted;
                var button = surface.GetComponent<Button>();
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(() =>
                {
                    selectedBuilding = index;
                    buildingDetails.text = canBuild ? name + " · 工作台和围栏将一起建成" : name + " · " + location;
                    RefreshBuildAction();
                    buildingList.RefreshItems();
                });
            }
        }

        private void ShowHubPanel(RectTransform overlay)
        {
            CloseHubPanel();
            missions.Hide();
            archive.Hide();
            openHubPanel = overlay;
            overlay.SetAsLastSibling();
            overlay.gameObject.SetActive(true);
        }

        private void OpenConstruction()
        {
            selectedBuilding = -1;
            buildingDetails.text = "";
            RefreshBuildAction();
            ShowHubPanel(buildOverlay);
            buildingList.ScrollTo(0);
            buildingList.RefreshItems();
        }

        private void OpenConstructionOrBriefing()
        {
            if (Camp.Level.Id == 1)
            {
                OpenConstruction();
            }
            else
            {
                owner.PrepareCamp();
            }
        }

        private void CloseHubPanel()
        {
            if (openHubPanel == null)
            {
                return;
            }

            bool systemOpen = openHubPanel == systemOverlay;
            openHubPanel.gameObject.SetActive(false);
            openHubPanel = null;
            if (systemOpen)
            {
                SaveSystemSettings();
            }
        }

        private void PrepareFromBuild()
        {
            if (!CanBuildFacility(selectedBuilding) || StoryPlaying)
            {
                return;
            }

            CloseHubPanel();
            owner.PrepareCamp();
        }

        private bool CanBuildFacility(int index)
        {
            return index >= 0 && Camp.ArrivalSeen && Camp.Level.Id == 1
                && (Buildings[index].Icon == CampPiece.Workbench || Buildings[index].Icon == CampPiece.CampFence);
        }

        private void RefreshBuildAction()
        {
            bool canBuild = CanBuildFacility(selectedBuilding);
            buildAction.gameObject.SetActive(canBuild);
            buildAction.interactable = canBuild && !StoryPlaying;
        }

        private void RefreshHubPanels()
        {
            inventoryWood.text = wood.text;
            inventoryStone.text = stone.text;
            buildingStatus.text = Camp.ArrivalSeen ? Camp.Level.Name + "　Lv." + Camp.Level.Id : "漂流抵达";
            if (buildOverlay.gameObject.activeInHierarchy)
            {
                buildingList.RefreshItems();
            }

            RefreshBuildAction();
        }

        private void OpenMail()
        {
            var journey = owner.Journey;
            bool receivedChartReply = journey.StoryStep == CampaignStep.Complete && journey.Ending == CampaignEnding.Chart;
            mailText.text = receivedChartReply ? "港口来信\n\n" + owner.Art.Campaign.SceneAt(journey, CampaignStep.Epilogue).dialogue.lines[0] : "暂无邮件";
            ShowHubPanel(mailOverlay);
        }

        private void CreateSystemVolume(CampUI ui, RectTransform panel)
        {
            ui.Text("VolumeTitle", panel, .08f, .48f, .74f, .67f, 26, "总音量", CampUI.Cream, bold: true);
            volumePercent = ui.Text("VolumePercent", panel, .75f, .48f, .92f, .67f, 23, "", CampUI.Mint);
            volumePercent.alignment = TextAlignmentOptions.MidlineRight;
            var area = CampUI.Area("MasterVolume", panel, .08f, .18f, .92f, .46f);
            area.gameObject.AddComponent<Image>().color = Color.clear;
            var track = ui.Panel("Track", area, 0, .39f, 1, .61f, CampPiece.Track);
            var range = CampUI.Area("HandleRange", area, 0, 0, 1, 1);
            range.offsetMin = new Vector2(14, 0);
            range.offsetMax = new Vector2(-14, 0);
            var handle = ui.Panel("Handle", range, 0, .24f, 0, .76f, CampPiece.Badge);
            handle.sizeDelta = new Vector2(28, 0);
            masterVolume = area.gameObject.AddComponent<Slider>();
            masterVolume.fillRect = ui.Panel("Fill", track, 0, 0, 1, 1, CampPiece.Fill);
            masterVolume.handleRect = handle;
            masterVolume.targetGraphic = handle.GetComponent<Image>();
            masterVolume.onValueChanged.AddListener(ChangeMasterVolume);
        }

        private void OpenSystem()
        {
            bool available = GameSettings.IsInitialized;
            float value = available ? AudioManager.MasterVolume : 1;
            masterVolume.SetValueWithoutNotify(value);
            masterVolume.interactable = available;
            volumePercent.text = Mathf.RoundToInt(value * 100) + "%";
            ShowHubPanel(systemOverlay);
        }

        private void ChangeMasterVolume(float value)
        {
            if (GameSettings.IsInitialized)
            {
                GameSettings.SetMasterVolume(value, saveImmediately: false);
                volumePercent.text = Mathf.RoundToInt(value * 100) + "%";
                volumeChanged = true;
            }
        }

        private void SaveSystemSettings()
        {
            if (!volumeChanged || !GameSettings.IsInitialized)
            {
                return;
            }

            try
            {
                GameSettings.Save();
                volumeChanged = false;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogWarning("Camp settings save failed: " + error.Message);
            }
        }
    }
}
