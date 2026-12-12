using System;
using System.Collections.Generic;
using System.Linq;
using Game.HotUpdate.Camp;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.HotUpdate.Client
{
    /// <summary>玩家成长与长期目标展示；经验和任务完成仍由 JourneyProgress 结算。</summary>
    public sealed class PlayerProfileView
    {
        private enum ProfileTab
        {
            Journal, Goals, Statistics
        }

        private readonly GameObject root;
        private readonly GameObject details;
        private readonly ClientArt art;
        private readonly CampUI ui;
        private readonly JourneyProgress journey;
        private readonly TravelerIdentityView editor;
        private readonly Image avatar;
        private readonly Button editProfile;
        private readonly TMP_Text identity;
        private readonly TMP_Text rank;
        private readonly TMP_Text experience;
        private readonly TMP_Text[] statistics = new TMP_Text[6];
        private readonly Toggle goalsTab;
        private readonly Toggle statisticsTab;
        private readonly Toggle journalTab;
        private readonly RectTransform goalsPage;
        private readonly RectTransform statisticsPage;
        private readonly RectTransform journalPage;
        private readonly Button refreshServer;
        private readonly Image experienceFill;
        private readonly List<(TMP_Text Progress, Image Fill)> goals = new List<(TMP_Text, Image)>();
        private RectTransform journalList;
        private bool firstSetup;
        public bool Visible => root.activeSelf;

        public PlayerProfileView(Transform parent, ClientArt art, JourneyProgress journey, Action refreshServer, Action refreshHub)
        {
            this.art = art;
            this.journey = journey;
            ui = new CampUI(art);
            var overlay = CampUI.Overlay("PlayerProfileDetails", parent, rightClickBack: CloseTop);
            root = overlay.gameObject;
            var panel = ui.Panel("PlayerArchive", overlay, .125f, .092f, .875f, .908f);
            details = panel.gameObject;
            ui.Glyph(CampPiece.User, panel, .043f, .877f, .092f, .966f, CampUI.Mint);
            ui.Text("Heading", panel, .102f, .877f, .251f, .966f, CampUI.TitleSize, "旅人档案", CampUI.Cream, bold: true);
            editProfile = ui.ActionButton("EditProfile", panel, .252f, .873f, .408f, .975f, "编辑资料", () => OpenEditor(false), icon: CampPiece.Edit);
            ui.ActionButton("CloseProfile", panel, .867f, .873f, .988f, .975f, "关闭", Hide, icon: CampPiece.Close);
            CampUI.Divider(panel, .047f, .852f, .97f, .854f);

            var traveler = ui.Panel("Traveler", panel, .044f, .211f, .335f, .845f, CampPiece.Card);
            avatar = CampUI.Area("Avatar", traveler, .094f, .338f, .906f, .96f).gameObject.AddComponent<Image>();
            avatar.preserveAspect = true;
            avatar.raycastTarget = false;
            identity = ui.Text("Identity", traveler, .06f, .247f, .94f, .345f, 34, "", CampUI.Cream, bold: true);
            identity.richText = false;
            identity.alignment = TextAlignmentOptions.Center;
            identity.enableWordWrapping = false;
            identity.overflowMode = TextOverflowModes.Ellipsis;
            rank = ui.Text("Rank", traveler, .06f, .175f, .94f, .247f, 22, "", CampUI.Gold, bold: true);
            rank.alignment = TextAlignmentOptions.Center;
            experience = ui.Text("Experience", traveler, .09f, .09f, .91f, .162f, 19, "", CampUI.Muted);
            experience.alignment = TextAlignmentOptions.Center;
            experienceFill = ui.Meter(traveler, .104f, .059f, .896f, .085f);

            var tabs = CampUI.Area("ProfileTabs", panel, .358f, .765f, .968f, .849f);
            var tabGroup = tabs.gameObject.AddComponent<ToggleGroup>();
            journalTab = CreateTab(tabGroup, "JournalTab", "海岛手记", 0, .252f, OpenJournal);
            goalsTab = CreateTab(tabGroup, "GoalsTab", "旅程目标", .252f, .504f, () => SelectTab(ProfileTab.Goals));
            statisticsTab = CreateTab(tabGroup, "StatisticsTab", "统计", .504f, .684f, () => SelectTab(ProfileTab.Statistics));
            goalsPage = CampUI.Area("GoalsPage", panel, .358f, .13f, .968f, .758f);
            statisticsPage = CampUI.Area("StatisticsPage", panel, .358f, .13f, .956f, .758f);
            journalPage = CampUI.Area("JournalPage", panel, .358f, .13f, .968f, .758f);

            var statNames = new[] { "防守胜利", "主线通关", "击败敌人", "累计建塔", "强化选择", "营地等级" };
            for (int i = 0; i < statistics.Length; i++)
            {
                float left = i % 3 * .337f;
                float top = 1 - i / 3 * .227f;
                var tile = ui.Panel(statNames[i], statisticsPage, left, top - .244f, left + .326f, top, CampPiece.Card);
                ui.Text("Caption", tile, .08f, .56f, .92f, .86f, 21, statNames[i], CampUI.Muted);
                statistics[i] = ui.Text("Value", tile, .08f, .13f, .92f, .56f, 34, "", CampUI.Cream, bold: true);
            }

            int count = journey.Tasks.Count;
            const float goalHeight = 116;
            const float goalStride = 106;
            float listHeight = goalHeight + Mathf.Max(0, count - 1) * goalStride;
            var list = CampUI.ScrollList("JourneyGoals", goalsPage, 0, 0, 1, 1, listHeight);
            for (int i = 0; i < count; i++)
            {
                var task = journey.Tasks[i];
                float top = 1 - i * goalStride / listHeight;
                var row = ui.Panel("JourneyTask " + task.Id, list, 0, top - goalHeight / listHeight, 1, top, CampPiece.Card);
                row.GetComponent<Image>().raycastTarget = false;
                ui.Text("GoalTitle", row, .05f, .55f, .68f, .905f, CampUI.BodySize, task.Name, CampUI.Cream, bold: true);
                ui.Text("GoalDescription", row, .05f, .135f, .682f, .55f, CampUI.DetailSize, task.Description, CampUI.Cream);
                var progress = ui.Text("GoalProgress", row, .711f, .342f, .952f, .87f, 19, "", CampUI.Mint);
                progress.alignment = TextAlignmentOptions.MidlineRight;
                goals.Add((progress, ui.Meter(row, .718f, .159f, .951f, .256f)));
            }

            this.refreshServer = ui.ActionButton("RefreshServer", panel, .807f, .02f, .967f, .124f, "刷新服务器", refreshServer);
            SetServerRefreshAvailable(false);
            editor = new TravelerIdentityView(overlay, art, journey, () =>
            {
                CloseEditor();
                refreshHub();
            }, CloseEditor);
            SelectTab(ProfileTab.Journal);
            root.SetActive(false);
        }

        private Toggle CreateTab(ToggleGroup group, string name, string title, float left, float right, Action select)
        {
            var surface = ui.Panel(name, group.transform, left, 0, right, 1, CampPiece.Tab);
            var toggle = surface.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = surface.GetComponent<Image>();
            toggle.transition = Selectable.Transition.None;
            toggle.SetIsOnWithoutNotify(false);
            toggle.group = group;
            toggle.onValueChanged.AddListener(selected =>
            {
                if (selected)
                {
                    select();
                }
            });
            var label = ui.Text("Caption", surface, .08f, .13f, .92f, .87f, CampUI.ActionSize, title, CampUI.Cream, bold: true);
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            return toggle;
        }

        private void SelectTab(ProfileTab tab)
        {
            var selected = tab switch
            {
                ProfileTab.Goals => goalsTab,
                ProfileTab.Statistics => statisticsTab,
                _ => journalTab
            };
            selected.SetIsOnWithoutNotify(true);
            goalsPage.gameObject.SetActive(tab == ProfileTab.Goals);
            statisticsPage.gameObject.SetActive(tab == ProfileTab.Statistics);
            journalPage.gameObject.SetActive(tab == ProfileTab.Journal);
            ui.Style(goalsTab.image, tab == ProfileTab.Goals ? CampPiece.ActiveTab : CampPiece.Tab);
            ui.Style(statisticsTab.image, tab == ProfileTab.Statistics ? CampPiece.ActiveTab : CampPiece.Tab);
            ui.Style(journalTab.image, tab == ProfileTab.Journal ? CampPiece.ActiveTab : CampPiece.Tab);
        }

        private void OpenJournal()
        {
            if (journalList != null)
            {
                journalList.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(journalList.gameObject);
            }

            var records = JournalRecords().ToArray();
            const float rowHeight = 132;
            const float rowStride = 118;
            float height = rowHeight + Mathf.Max(0, records.Length - 1) * rowStride;
            var content = CampUI.ScrollList("Entries", journalPage, 0, 0, 1, 1, height);
            journalList = (RectTransform)content.parent;
            for (int i = 0; i < records.Length; i++)
            {
                float top = 1 - i * rowStride / height;
                var record = records[i];
                var row = ui.Panel("Entry " + i, content, 0, top - rowHeight / height, 1, top, CampPiece.Card);
                row.GetComponent<Image>().raycastTarget = false;
                ui.Glyph(record.Icon, row, .025f, .25f, .089f, .75f, CampUI.Gold);
                ui.Text("Title", row, .107f, .558f, .947f, .843f, CampUI.BodySize, record.Title, CampUI.Cream, bold: true);
                var summary = ui.Text("Summary", row, .107f, .161f, .947f, .541f, CampUI.DetailSize, record.Summary, CampUI.Cream);
                summary.richText = false;
                summary.fontSizeMin = 21;
            }

            if (records.Length == 0)
            {
                ui.Text("Empty", content, .065f, .12f, .935f, .88f, 25, "暂无故事或发现", CampUI.Muted);
            }

            SelectTab(ProfileTab.Journal);
        }

        private IEnumerable<(CampPiece Icon, string Title, string Summary)> JournalRecords()
        {
            if (!journey.Camp.ArrivalSeen)
            {
                yield break;
            }

            yield return (CampPiece.Journal, "序章 · 潮汐之后", "风暴把我和小船冲上了海滩。我在草地上搭起帐篷，点燃了篝火。");
            if (!journey.Camp.ExpeditionUnlocked)
            {
                yield break;
            }

            yield return (CampPiece.Journal, "林间信号", "林道那头传来三短一长的钟声。山上的钟紧接着应了一遍。");
            if (journey.StoryStep > CampaignStep.OutpostSupplies)
            {
                yield return (CampPiece.User, "桥对岸的阿澜", "阿澜在桥对岸呼救。守住哨门时，他会从桥底去剪断铃绳。");
            }

            if (journey.StoryStep > CampaignStep.OutpostReturn)
            {
                yield return (CampPiece.Compass, "种子和一张湿地图", "我们从哨站带回种子、取水工具和一张巡检图。图上的蓝线从营地一直通向瀑布。");
            }

            if (journey.StoryStep > CampaignStep.WaterPoint)
            {
                yield return (CampPiece.Waves, "倒流的溪", "接力站反复转送求救钟声，连溪水也倒流了。巡检记录写着，涨潮后敲两声慢钟。");
            }

            if (journey.StoryStep > CampaignStep.SluiceReturn)
            {
                yield return (CampPiece.Compass, "刻着灯塔印记的铜轮", "溪水恢复了流向。我们在闸底找到一只带灯塔印记的铜轮，修灯时或许能用上。");
            }

            if (journey.StoryStep > CampaignStep.RidgeReturn)
            {
                string ridge = journey.RelayHeld ? "主站已停，副站仍亮着。副站送来了白崖两条路的入口情报。"
                    : "主站的求救钟停了。站里的刻度牌写着，敲两声慢钟后才能打开回潮闸。";
                yield return (CampPiece.Journal, "最后一盏灯", ridge);
            }

            if (journey.StoryStep > CampaignStep.SecondBell)
            {
                yield return (CampPiece.Waves, "两声慢钟", "第一声钟响，巨像抬起头。第二声响过，它沿潮沟转了身。");
            }

            if (journey.StoryStep > CampaignStep.EndingChoice)
            {
                yield return (CampPiece.Journal, "天亮以后", "灯塔照亮了航道。救援船循着灯光绕开暗礁，在海湾靠岸。");
            }

            if (journey.StoryStep == CampaignStep.Complete)
            {
                var epilogue = art.Campaign.SceneAt(journey, CampaignStep.Epilogue).dialogue;
                string summary = epilogue.lines[0].Replace("{traveler}", journey.KeeperName ?? journey.Nickname);
                yield return (CampPiece.Journal, epilogue.title, summary);
            }
        }

        public void SetServerRefreshAvailable(bool canRefresh)
        {
            refreshServer.interactable = canRefresh;
        }

        public void Show(bool showFirstSetup = false)
        {
            OpenJournal();
            Refresh();
            root.transform.SetAsLastSibling();
            root.SetActive(true);
            if (showFirstSetup)
            {
                OpenEditor(true);
            }
            else
            {
                editor.Hide();
                details.SetActive(true);
            }
        }

        public void Hide()
        {
            editor.Hide();
            root.SetActive(false);
        }

        public void CloseTop()
        {
            if (editor.Visible)
            {
                CloseEditor();
            }
            else
            {
                Hide();
            }
        }

        private void OpenEditor(bool showFirstSetup)
        {
            firstSetup = showFirstSetup;
            details.SetActive(false);
            editor.Show(firstSetup);
        }

        private void CloseEditor()
        {
            editor.Hide();
            if (firstSetup)
            {
                root.SetActive(false);
            }
            else
            {
                details.SetActive(true);
            }
        }

        public void Refresh()
        {
            var level = journey.Level;
            var next = journey.NextLevel;
            editProfile.interactable = journey.Camp.ArrivalSeen;
            avatar.sprite = art.Portrait(journey.Appearance);
            identity.text = journey.Nickname;
            rank.text = "Lv." + level.Id + "  " + level.Title;
            experience.text = next == null ? "探索经验 " + journey.Experience + " · 已满级" : "探索经验 " + journey.Experience + " / " + next.Experience;
            float progress = next == null ? 1 : (float)(journey.Experience - level.Experience) / (next.Experience - level.Experience);
            CampUI.SetProgress(experienceFill, progress);
            statistics[0].text = journey.Victories.ToString();
            statistics[1].text = journey.ClearedStages.ToString();
            statistics[2].text = journey.EnemiesKilled.ToString();
            statistics[3].text = journey.TowersBuilt.ToString();
            statistics[4].text = journey.CardsChosen.ToString();
            statistics[5].text = "Lv." + journey.Camp.Level.Id;
            for (int i = 0; i < goals.Count; i++)
            {
                var task = journey.Tasks[i];
                int current = journey.Progress(task);
                bool completed = journey.Completed(task);
                goals[i].Progress.text = (completed ? "已达成" : current + " / " + task.Target)
                    + "\n经验 +" + task.Experience;
                CampUI.SetProgress(goals[i].Fill, completed ? 1 : current / (float)task.Target);
            }
        }
    }
}
