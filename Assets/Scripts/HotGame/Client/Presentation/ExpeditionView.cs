using System;
using System.Linq;
using System.Threading;
using Game.HotUpdate.Camp;
using Game.HotUpdate.TowerDefense.Domain;
using Game.Resource;
using TMPro;
using Game.Framework.UI;
using UnityEngine;
using UnityEngine.UI;
using static Game.HotUpdate.Client.ExpeditionChrome;
using GameLog = Game.Framework.Logger;

namespace Game.HotUpdate.Client
{
    /// <summary>出征选关与准备；确认出征前展示所选关卡的情报。</summary>
    public sealed class ExpeditionView
    {
        private const float StageButtonHeight = 94;
        private const float BriefingBottom = .188f;
        private const float BriefingTop = .717f;
        private const float BriefingSideInset = .016f;

        private readonly ClientFlow owner;
        private readonly ExpeditionChrome ui;
        private readonly CampUI campUi;
        private readonly GameObject root;
        private readonly RectTransform selectionPage;
        private readonly RectTransform preparationPage;
        private GameObject intelRoot;
        private TMP_Text heading;
        private TMP_Text chapter;
        private TMP_Text objective;
        private UIVirtualList stageList;
        private string[] stageLabels;
        private int previewStageIndex = -1;
        private TMP_Text previewTitle;
        private TMP_Text previewObjective;
        private TMP_Text previewDetails;
        private TMP_Text previewMapStatus;
        private Image previewMap;
        private TMP_Text briefingMapStatus;
        private Image briefingMap;
        private Button confirmStage;
        private CancellationTokenSource mapRequest;
        private Sprite mapAsset;
        private TMP_Text enemyTotal;
        private TMP_Text gold;
        private TMP_Text objectiveValue;
        private TMP_Text objectiveCaption;
        private (TMP_Text Wood, TMP_Text Stone) victorySupplies;
        private (TMP_Text Wood, TMP_Text Stone) defeatSupplies;
        private TMP_Text victorySupplyCaption;
        private TMP_Text defeatSupplyCaption;
        private TMP_Text goal;
        private TMP_Text goalFailure;
        private TMP_Text suppliesNote;
        private TMP_Text clearGold;
        private TMP_Text status;
        private RectTransform towerArea;
        private RectTransform enemyArea;
        private Button back;
        private Button chooseStage;
        private Button confirm;
        private TMP_Text confirmCaption;
        private Button intel;
        private ExpeditionPlan activePlan;
        public bool Visible => root.activeSelf;

        public ExpeditionView(Transform parent, ClientFlow owner)
        {
            this.owner = owner;
            ui = new ExpeditionChrome(owner.Art);
            campUi = new CampUI(owner.Art);
            var overlay = CampUI.Overlay("ExpeditionPreparation", parent, 1, Hide);
            root = overlay.gameObject;
            var artwork = CampUI.Area("Landscape", overlay, 0, 0, 1, 1);
            Texture("OutpostPainting", owner.Art.ExpeditionBackdrop, artwork, AspectRatioFitter.AspectMode.EnvelopeParent);
            selectionPage = CampUI.Area("ExpeditionStageSelection", overlay, 0, 0, 1, 1);
            BuildStageSelector(selectionPage);
            preparationPage = CampUI.Area("ExpeditionBriefing", overlay, 0, 0, 1, 1);
            var page = CampUI.Area("ExpeditionPanel", preparationPage, .11f, 0, .89f, 1);
            back = campUi.ActionButton("BackExpedition", preparationPage, .908f, .928f, .986f, .993f, "返回", Hide);
            BuildHeader(page);
            BuildOverview(page);
            BuildBriefingMap(page);
            BuildFooter(page);
            BuildIntel(preparationPage);
            preparationPage.gameObject.SetActive(false);
            root.SetActive(false);
        }

        private void BuildHeader(RectTransform page)
        {
            campUi.Text("PageTitle", page, .015f, .94f, .421f, .991f, CampUI.TitleSize, "防御作战 · 关卡准备", CampUI.Cream, bold: true);
            CampUI.Divider(page, .015f, .931f, .271f, .933f);
            var banner = CampUI.Area("ChapterStandard", page, .015f, .768f, .106f, .925f);
            Texture("ForestCrest", owner.Art.ExpeditionBanner, banner, AspectRatioFitter.AspectMode.FitInParent);
            chapter = campUi.Text("Chapter", page, .116f, .886f, .547f, .925f, 30, "", CampUI.Mint, bold: true);
            heading = campUi.Text("Heading", page, .114f, .812f, .613f, .892f, 72, "", CampUI.Cream, bold: true);
            objective = campUi.Text("Objective", page, .118f, .762f, .89f, .811f, CampUI.BodySize, "", CampUI.Cream);
        }

        private void BuildStageSelector(RectTransform page)
        {
            var backFrame = Frame("BackStageSelection", page, .899f, .916f, .986f, .988f, ExpeditionFrameStyle.Secondary);
            LabeledButton(backFrame, "返回", Hide, out _, CampUI.ActionSize);
            ui.Title("StageSelectionTitle", page, .11f, .819f, .66f, .9f, CampUI.TitleSize, "选择关卡");
            Rule(page, .11f, .802f, .89f, .804f, new Color(.90f, .75f, .50f, .65f));
            var selector = CampUI.ScrollList("StageSelector", page, .11f, .108f, .352f, .777f, 0);
            var scroll = selector.parent.GetComponent<ScrollRect>();
            scroll.scrollSensitivity = StageButtonHeight;
            stageList = scroll.gameObject.AddComponent<UIVirtualList>();
            var template = Frame("StageRowTemplate", page, 0, 0, 0, 0, ExpeditionFrameStyle.Slate);
            Bind(template, () => { });
            ui.Title("StageNumber", template, .069f, .56f, .83f, .91f, 22, "");
            ui.Text("StageName", template, .069f, .1f, .86f, .55f, 27, "", Ink);
            ui.Icon(ExpeditionGlyph.Lock, template, .868f, .31f, .94f, .69f);
            template.gameObject.SetActive(false);
            stageLabels = new string[owner.Stages.Count];
            int sideNumber = 0;
            for (int index = 0; index < stageLabels.Length; index++)
            {
                var stage = owner.Stages[index];
                stageLabels[index] = owner.Art.Campaign.IsSideBattle(stage.Id) ? "支线 " + (++sideNumber).ToString("00") : "第 " + stage.Id + " 章";
            }

            stageList.Configure(scroll, template.gameObject, StageButtonHeight, spacing: 5);
            selector.anchorMax = new Vector2(.96f, 1);
            stageList.SetItemCount(stageLabels.Length, BindStageRow);

            var panel = Frame("StagePreview", page, .374f, .108f, .89f, .777f, ExpeditionFrameStyle.Panel);
            panel.GetComponent<ExpeditionFrame>().raycastTarget = true;
            previewTitle = ui.Title("PreviewTitle", panel, .039f, .859f, .96f, .969f, 40, "");
            var mapFrame = Frame("StageMapFrame", panel, .038f, .329f, .962f, .848f, ExpeditionFrameStyle.Slate);
            var map = CampUI.Area("StageMap", mapFrame, .014f, .024f, .986f, .976f);
            previewMap = map.gameObject.AddComponent<Image>();
            previewMap.preserveAspect = true;
            previewMap.raycastTarget = false;
            previewMapStatus = ui.Text("StageMapStatus", mapFrame, .05f, .39f, .95f, .61f, 23, "", Muted);
            previewMapStatus.alignment = TextAlignmentOptions.Center;
            previewObjective = ui.Text("PreviewObjective", panel, .04f, .2f, .96f, .319f, CampUI.BodySize, "", Ink, wrap: true);
            previewDetails = ui.Text("PreviewDetails", panel, .04f, .06f, .69f, .191f, CampUI.DetailSize, "", Ink, wrap: true);
            var confirmFrame = Frame("ConfirmStageSelection", panel, .729f, .041f, .962f, .197f, ExpeditionFrameStyle.Primary);
            confirmStage = LabeledButton(confirmFrame, "确定", ConfirmStageSelection, out _, CampUI.ActionSize, primary: true);
        }

        private void BindStageRow(GameObject cell, int index)
        {
            var stage = owner.Stages[index];
            bool available = owner.CanSelectStage(stage.Id);
            cell.name = "Chapter" + stage.Id;
            cell.GetComponent<ExpeditionFrame>().Style = index == previewStageIndex ? ExpeditionFrameStyle.Selected : ExpeditionFrameStyle.Slate;
            var number = cell.transform.Find("StageNumber").GetComponent<TMP_Text>();
            number.text = stageLabels[index];
            number.color = available ? Color.white : Muted;
            var name = cell.transform.Find("StageName").GetComponent<TMP_Text>();
            name.text = stage.Name;
            name.color = available ? Ink : Muted;
            cell.transform.Find("LockIcon").gameObject.SetActive(!available);
            var button = cell.GetComponent<Button>();
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => PreviewStage(index));
        }

        private void BuildOverview(RectTransform page)
        {
            var panel = campUi.Panel("BattleBrief", page, BriefingSideInset, BriefingBottom, .552f, BriefingTop);
            Section(panel, ExpeditionGlyph.Swords, "关卡概览", .887f, .969f, .252f);
            var metrics = campUi.Panel("OverviewMetrics", panel, .041f, .665f, .959f, .883f, CampPiece.Card);
            const float third = 1f / 3f;
            var divider = new Color(.76f, .68f, .46f, .40f);
            Rule(metrics, third, .16f, third + .0012f, .84f, divider);
            Rule(metrics, 2 * third, .16f, 2 * third + .0012f, .84f, divider);
            enemyTotal = Metric(metrics, 0, ExpeditionGlyph.Swords, "敌军总数", out _);
            gold = Metric(metrics, third, ExpeditionGlyph.Coins, "初始金币", out _);
            objectiveValue = Metric(metrics, 2 * third, ExpeditionGlyph.Gate, "基地耐久", out objectiveCaption);

            Section(panel, ExpeditionGlyph.Flag, "关卡目标", .576f, .658f, .252f);
            var goals = campUi.Panel("ObjectiveCard", panel, .041f, .324f, .959f, .572f, CampPiece.Card);
            campUi.Glyph(CampPiece.Check, goals, .045f, .563f, .097f, .811f, CampUI.Mint);
            campUi.Glyph(CampPiece.Shield, goals, .045f, .189f, .097f, .437f, CampUI.Gold);
            goal = campUi.Text("DefenseGoal", goals, .116f, .532f, .94f, .842f, CampUI.BodySize, "", CampUI.Cream);
            goalFailure = campUi.Text("FailureCondition", goals, .116f, .158f, .94f, .468f, CampUI.BodySize, "", CampUI.Cream);

            Section(panel, ExpeditionGlyph.Chest, "局内奖励", .238f, .32f, .252f);
            var rewards = campUi.Panel("RewardPreview", panel, .041f, .03f, .959f, .234f, CampPiece.Card);
            Rule(rewards, .5f, .22f, .5012f, .78f, divider);
            var coins = Reward(rewards, 0, ExpeditionGlyph.Coins, "防守金币");
            clearGold = ui.Number("RewardAmount", coins, .642f, .12f, .952f, .88f, 31);
            Reward(rewards, .5f, ExpeditionGlyph.Scroll, "首张强化");
        }

        private TMP_Text Metric(Transform band, float left, ExpeditionGlyph glyph, string label, out TMP_Text caption)
        {
            var cell = CampUI.Area(label, band, left, 0, left + 1f / 3f, 1);
            ui.Icon(glyph, cell, .14f, .18f, .40f, .82f);
            caption = ui.Title("Caption", cell, .445f, .59f, .96f, .917f, 26, label);
            return ui.Number("Value", cell, .445f, .068f, .96f, .595f, 51);
        }

        private (TMP_Text Wood, TMP_Text Stone) Supply(Transform panel, float left, float right, bool won, out TMP_Text caption)
        {
            var card = campUi.Panel(won ? "VictorySupply" : "DefeatSupply", panel, left, 0, right, 1, CampPiece.Card);
            ui.Icon(won ? ExpeditionGlyph.Laurel : ExpeditionGlyph.BrokenGate, card, .045f, .375f, .207f, .922f);
            string title = won ? "守住防线" : "基地失守";
            caption = ui.Title("Outcome", card, .226f, .558f, .467f, .941f, 27, title);
            if (!won)
            {
                caption.enableVertexGradient = false;
                caption.color = Loss;
            }

            ui.Text("Result", card, .469f, .562f, .95f, .936f, 20, won ? "（胜利）" : "（失败）", won ? Gold : Loss);
            ui.Icon(ExpeditionGlyph.Wood, card, .216f, .108f, .324f, .499f);
            ui.Icon(ExpeditionGlyph.Stone, card, .592f, .108f, .70f, .499f);
            var wood = ui.Text("Wood", card, .334f, .096f, .588f, .505f, 22, "", Ink);
            var stone = ui.Text("Stone", card, .712f, .096f, .953f, .505f, 22, "", Ink);
            return (wood, stone);
        }

        private RectTransform Reward(Transform band, float left, ExpeditionGlyph icon, string caption)
        {
            var block = CampUI.Area(icon + "Reward", band, left, 0, left + .5f, 1);
            ui.Icon(icon, block, .127f, .16f, .293f, .84f);
            ui.Title("RewardLabel", block, .339f, .12f, .624f, .88f, 27, caption);
            return block;
        }

        private void BuildBriefingMap(RectTransform page)
        {
            const float mapWidth = .388f;
            const float mapRight = 1 - BriefingSideInset;
            var panel = campUi.Panel("BriefingMap", page, mapRight - mapWidth, BriefingBottom, mapRight, BriefingTop);
            chooseStage = campUi.ActionButton("ChooseExpeditionStage", panel, .3f, .787f, .7f, .96f, "选择关卡", ShowStageSelection);
            var map = CampUI.Area("MapImage", panel, .035f, .213f, .965f, .775f);
            briefingMap = map.gameObject.AddComponent<Image>();
            briefingMap.preserveAspect = true;
            briefingMap.raycastTarget = false;
            briefingMap.enabled = false;
            briefingMapStatus = campUi.Text("MapStatus", panel, .07f, .39f, .93f, .61f, 23, "", CampUI.Muted);
            briefingMapStatus.alignment = TextAlignmentOptions.Center;
            intel = campUi.ActionButton("OpenExpeditionIntel", panel, .703f, .028f, .953f, .209f, "详情", OpenIntel);
        }

        private void BuildFooter(RectTransform page)
        {
            status = ui.Text("ExpeditionStatus", page, .15f, .146f, .85f, .184f, 19, "", Ink);
            status.alignment = TextAlignmentOptions.Center;
            var button = campUi.Panel("ConfirmExpedition", page, .407f, .044f, .593f, .139f, CampPiece.Primary);
            confirm = CampUI.BindButton(button, Confirm, CampPiece.Primary);
            campUi.Glyph(CampPiece.Flag, button, .19f, .2f, .355f, .8f, campUi.PrimaryInk);
            confirmCaption = campUi.Text("Caption", button, .367f, .12f, .94f, .88f, CampUI.ActionSize, "确认出征", campUi.PrimaryInk, bold: true);
            confirmCaption.enableWordWrapping = false;
        }

        private void BuildIntel(RectTransform page)
        {
            var overlay = CampUI.Overlay("ExpeditionIntel", page, .88f, Hide);
            intelRoot = overlay.gameObject;
            var panel = campUi.Panel("IntelPanel", overlay, .113f, .151f, .887f, .853f);
            Section(panel, ExpeditionGlyph.Scroll, "战场情报", .872f, .978f, .192f);
            ui.Title("TowersHeading", panel, .051f, .766f, .451f, .856f, 29, "可部署防御塔");
            ui.Title("EnemiesHeading", panel, .494f, .766f, .95f, .856f, 29, "敌军情报");
            towerArea = CampUI.Area("TowerArea", panel, .05f, .386f, .455f, .756f);
            enemyArea = CampUI.Area("EnemyArea", panel, .495f, .386f, .95f, .756f);
            ui.Title("SuppliesHeading", panel, .051f, .304f, .451f, .374f, 29, "营地补给");
            var supplies = CampUI.Area("CampSupplies", panel, .05f, .157f, .95f, .300f);
            victorySupplies = Supply(supplies, 0, .45f, true, out victorySupplyCaption);
            defeatSupplies = Supply(supplies, .494f, 1, false, out defeatSupplyCaption);
            suppliesNote = ui.Text("SuppliesNote", panel, .05f, .049f, .69f, .139f, 21, "", Muted, wrap: true);
            campUi.ActionButton("CloseExpeditionIntel", panel, .717f, .025f, .951f, .149f, "返回准备", () => intelRoot.SetActive(false));
            intelRoot.SetActive(false);
        }

        private Button LabeledButton(
            RectTransform rect,
            string label,
            Action action,
            out TMP_Text caption,
            int size,
            ExpeditionGlyph? icon = null,
            bool primary = false)
        {
            float left = icon.HasValue ? .336f : .08f;
            if (icon.HasValue)
            {
                ui.Icon(icon.Value, rect, .159f, .102f, .318f, .898f);
            }

            caption = primary
                ? ui.Text("Caption", rect, left, .10f, .926f, .90f, size, label, Dark)
                : ui.Title("Caption", rect, left, .10f, .926f, .90f, size, label);
            caption.fontStyle = FontStyles.Bold;
            caption.alignment = TextAlignmentOptions.Center;
            return Bind(rect, action);
        }

        private void Section(Transform parent, ExpeditionGlyph glyph, string title, float bottom, float top, float titleRight)
        {
            ui.Icon(glyph, parent, .024f, bottom, .064f, top);
            campUi.Text(title, parent, .076f, bottom, titleRight, top, 31, title, CampUI.Cream, bold: true);
            float middle = (top + bottom) * .5f;
            CampUI.Divider(parent, titleRight + .008f, middle - .0012f, .962f, middle + .0012f);
        }

        public void Show()
        {
            ShowPreparation(owner.Stage.Id);
        }

        private void ShowStageSelection()
        {
            if (activePlan == null || owner.Entering)
            {
                return;
            }

            preparationPage.gameObject.SetActive(false);
            selectionPage.gameObject.SetActive(true);
            root.transform.SetAsLastSibling();
            root.SetActive(true);
            int index = 0;
            while (index < owner.Stages.Count && owner.Stages[index].Id != activePlan.Stage.Id)
            {
                index++;
            }

            if (index < owner.Stages.Count)
            {
                PreviewStage(index);
                Canvas.ForceUpdateCanvases();
                stageList.ScrollTo(index);
            }
        }

        private void ShowPreparation(int stageId)
        {
            var plan = owner.PrepareExpedition(stageId);
            if (plan == null)
            {
                return;
            }

            activePlan = plan;
            intelRoot.SetActive(false);
            heading.text = plan.Stage.Name;
            chapter.text = plan.Chapter.title;
            objective.text = plan.Configuration.RelayRouteId == 0 ? plan.Chapter.objective : "守住主站。林道敌人会先经过点亮的副站。";
            UpdateBrief(plan);
            selectionPage.gameObject.SetActive(false);
            preparationPage.gameObject.SetActive(true);
            root.transform.SetAsLastSibling();
            root.SetActive(true);
            ShowBriefingMap();
            Refresh();
        }

        private void ShowBriefingMap()
        {
            ReleaseMapPreview();
            RequestStageMap(activePlan.Stage.MapAsset, briefingMap, briefingMapStatus);
        }

        private void ConfirmStageSelection()
        {
            if (selectionPage.gameObject.activeInHierarchy && previewStageIndex >= 0 && confirmStage.interactable)
            {
                ShowPreparation(owner.Stages[previewStageIndex].Id);
            }
        }

        private void PreviewStage(int index)
        {
            if (!selectionPage.gameObject.activeInHierarchy || previewStageIndex == index)
            {
                return;
            }

            ReleaseMapPreview();
            previewStageIndex = index;
            var stage = owner.Stages[index];
            var info = owner.Art.Campaign.Chapter(stage.Id);
            bool available = owner.CanSelectStage(stage.Id);
            previewTitle.text = stageLabels[index] + " · " + stage.Name;
            previewObjective.text = info.objective;
            previewDetails.text = string.Join(" · ", new[] { info.terrain, info.strategy, available ? null : "关卡尚未解锁" }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
            confirmStage.interactable = available && !owner.Entering;
            stageList.RefreshItems();
            RequestStageMap(stage.MapAsset, previewMap, previewMapStatus);
        }

        private void RequestStageMap(string address, Image map, TMP_Text mapStatus)
        {
            mapStatus.text = "正在加载地图…";
            var request = new CancellationTokenSource();
            mapRequest = request;
            LoadStageMap(address, map, mapStatus, request);
        }

        private async void LoadStageMap(string address, Image map, TMP_Text mapStatus, CancellationTokenSource request)
        {
            try
            {
                var asset = await ResourceManager.LoadAssetAsync<Sprite>(address, request.Token);
                if (mapRequest != request)
                {
                    ResourceManager.Release(asset);
                    return;
                }

                if (asset == null)
                {
                    mapStatus.text = "地图暂不可用";
                    return;
                }

                mapAsset = asset;
                map.sprite = asset;
                map.enabled = true;
                mapStatus.text = "";
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                if (mapRequest == request)
                {
                    mapStatus.text = "地图暂不可用";
                    GameLog.Warn("Could not load stage preview: " + error.Message);
                }
            }
            finally
            {
                if (mapRequest == request)
                {
                    mapRequest = null;
                }

                request.Dispose();
            }
        }

        internal void ReleaseMapPreview()
        {
            previewStageIndex = -1;
            var request = mapRequest;
            mapRequest = null;
            request?.Cancel();
            if (previewMap != null)
            {
                previewMap.enabled = false;
                previewMap.sprite = null;
            }

            if (briefingMap != null)
            {
                briefingMap.enabled = false;
                briefingMap.sprite = null;
            }

            ResourceManager.Release(mapAsset);
            mapAsset = null;
        }

        private void UpdateBrief(ExpeditionPlan plan)
        {
            var config = plan.Configuration;
            var brief = plan.Briefing;
            enemyTotal.text = brief.EnemyCount.ToString();
            gold.text = config.InitialGold.ToString();
            var camp = plan.CampLevel;
            victorySupplies.Wood.text = "木材 +" + camp.VictoryWood;
            victorySupplies.Stone.text = "石料 +" + camp.VictoryStone;
            defeatSupplies.Wood.text = "木材 +" + camp.DefeatWood;
            defeatSupplies.Stone.text = "石料 +" + camp.DefeatStone;
            suppliesNote.text = plan.Supplies ?? "出征补给按营地等级结算。";
            clearGold.text = "+" + brief.Waves.Sum(wave => (long)wave.RewardGold);
            UpdateObjective(config, brief.EnemyCount);
        }

        private void UpdateObjective(FightConfiguration config, int count)
        {
            var rule = config.Objective;
            bool hasBase = rule.HasBase;
            objectiveCaption.text = hasBase ? "基地耐久" : "逃脱上限";
            objectiveValue.text = (hasBase ? config.BaseHealth : rule.EscapesToDefeat - 1).ToString();
            victorySupplyCaption.text = hasBase ? "守住防线" : "完成拦截";
            defeatSupplyCaption.text = hasBase ? "基地失守" : "拦截失败";
            if (hasBase)
            {
                bool requiresAllKills = rule.Type == BattleObjectiveType.DefendBase;
                goal.text = requiresAllKills ? "击杀全部 " + count + " 名敌军。" : "守住" + rule.TargetName + "。";
                goalFailure.text = rule.TargetName + "耐久归零即失败。";
                return;
            }

            goal.text = "拦截前往" + rule.TargetName + "的敌军。";
            goalFailure.text = "累计逃脱 " + rule.EscapesToDefeat + " 名即失败。";
        }

        private void OpenIntel()
        {
            if (activePlan == null || owner.Entering)
            {
                return;
            }

            PopulateTowers(activePlan);
            PopulateEnemies(activePlan);
            intelRoot.SetActive(true);
        }

        private void PopulateTowers(ExpeditionPlan plan)
        {
            Clear(towerArea);
            var towers = plan.Configuration.Towers;
            const float stride = 76;
            float height = Mathf.Max(stride, towers.Length * stride);
            var list = CampUI.ScrollList("TowerRoster", towerArea, 0, 0, 1, 1, height);
            for (int index = 0; index < towers.Length; index++)
            {
                var tower = towers[index];
                float top = 1 - index * stride / height;
                var row = campUi.Panel(tower.Name, list, 0, top - 68 / height, 1, top, CampPiece.Card);
                ui.Title("TowerName", row, .060f, .104f, .66f, .897f, 24, tower.Name);
                ui.Icon(ExpeditionGlyph.Coins, row, .667f, .171f, .797f, .829f);
                int cost = tower.Id == plan.Configuration.OpeningDiscountTowerId
                    ? tower.BuildCost - plan.Configuration.OpeningDiscountGold : tower.BuildCost;
                ui.Text("BuildCost", row, .81f, .104f, .966f, .897f, 23, cost.ToString(), Gold);
            }
        }

        private void PopulateEnemies(ExpeditionPlan plan)
        {
            Clear(enemyArea);
            var enemies = plan.Briefing.Enemies;
            const float stride = 71;
            float height = Mathf.Max(stride, enemies.Count * stride);
            var list = CampUI.ScrollList("EnemyRoster", enemyArea, 0, 0, 1, 1, height);
            for (int index = 0; index < enemies.Count; index++)
            {
                var enemy = enemies[index];
                float top = 1 - index * stride / height;
                var row = campUi.Panel(enemy.Name, list, 0, top - 65 / height, 1, top, CampPiece.Card);
                ui.Title("EnemyName", row, .061f, .135f, .68f, .865f, 24, enemy.Name);
                var count = ui.Text("Count", row, .70f, .135f, .938f, .865f, 23, "×" + enemy.Count, Ink);
                count.alignment = TextAlignmentOptions.MidlineRight;
            }
        }

        private static void Clear(Transform parent)
        {
            foreach (Transform child in parent)
            {
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
        }

        public void Hide()
        {
            if (owner.Entering)
            {
                return;
            }

            if (intelRoot.activeSelf)
            {
                intelRoot.SetActive(false);
                return;
            }

            if (selectionPage.gameObject.activeSelf)
            {
                selectionPage.gameObject.SetActive(false);
                preparationPage.gameObject.SetActive(true);
                ShowBriefingMap();
                return;
            }

            owner.CancelExpedition();
            activePlan = null;
            ReleaseMapPreview();
            root.SetActive(false);
        }

        public void Refresh()
        {
            if (root == null)
            {
                return;
            }

            bool ready = !owner.Entering && activePlan != null;
            confirm.interactable = ready;
            intel.interactable = ready;
            back.interactable = !owner.Entering;
            chooseStage.interactable = ready;
            confirmCaption.text = owner.Entering ? "准备战场中…" : "确认出征";
            status.color = owner.ExpeditionError == null ? Ink : Loss;
            status.text = owner.ExpeditionError ?? (owner.Entering ? "正在载入战场资源" : "");
        }

        private async void Confirm()
        {
            if (owner.Entering || activePlan == null)
            {
                return;
            }

            var opening = owner.EnterBattleAsync();
            Refresh();
            bool started = await opening;
            if (root != null)
            {
                if (started)
                {
                    activePlan = null;
                    ReleaseMapPreview();
                    root.SetActive(false);
                }

                Refresh();
            }
        }
    }
}
