using System;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    public sealed partial class CombatHud
    {
        private const float TacticalTrainingDesignWidth = 564, TacticalTrainingDesignHeight = 905;
        private static readonly Color32 TrainingPaper = new Color32(246, 235, 214, 255);
        private static readonly Color32 TrainingMuted = new Color32(208, 191, 164, 255);
        private static readonly Color32 TrainingGold = new Color32(255, 222, 165, 255);
        private static readonly Color32 TrainingBronze = new Color32(151, 119, 73, 255);
        private static readonly Color32 TrainingCard = new Color32(37, 34, 30, 255);
        private static readonly Color32 TrainingSelected = new Color32(64, 52, 38, 255);
        private RectTransform tacticalTrainingContent;
        private Image trainingCrest, trainingDetailEmblem;
        // 응집로(0)·점화로(1)는 병렬로 양성하므로 진행 줄을 시설마다 하나씩 둔다.
        private readonly Image[] trainingLaneEmblems = new Image[2];
        private readonly TMP_Text[] trainingLaneCaptions = new TMP_Text[2], trainingLaneRemaining = new TMP_Text[2];
        private readonly RectTransform[] trainingLaneBars = new RectTransform[2], trainingLaneTips = new RectTransform[2];
        private TMP_Text trainingPowerValue, trainingRangeValue, trainingHealthValue;
        private RectTransform trainingAttackGlyph, trainingHealGlyph;
        private TMP_Text trainingUnitTime;
        private RectTransform trainingStats;

        private void BuildTacticalTrainingLayout(ObservatoryUi ui, GameRules gameRules)
        {
            trainingPanel.GetComponent<Image>().enabled = false;
            tacticalTrainingContent = ObservatoryUi.Rect(trainingPanel, "Training design", 0, 0,
                TacticalTrainingDesignWidth, TacticalTrainingDesignHeight);
            RectTransform surface = ObservatoryUi.Rect(tacticalTrainingContent, "Training frame", 0, 26,
                TacticalTrainingDesignWidth, TacticalTrainingDesignHeight - 26);
            var frame = surface.gameObject.AddComponent<TacticalHudFrame>();
            frame.ConfigureWindow(new Color32(24, 23, 23, 252), TrainingGold);
            frame.UseShape(TacticalFrameKind.TrainingWindow);
            trainingCrest = ui.Icon(tacticalTrainingContent, "Training crest", null, 237, 0, 90, 90);
            trainingCrest.enabled = false;

            var heading = trainingPanel.Find("Heading").GetComponent<TMP_Text>();
            MoveTrainingRect(heading.rectTransform, tacticalTrainingContent, 43, 99, 390, 66);
            heading.color = TrainingPaper;
            heading.fontSize = 44;
            var close = trainingPanel.Find("닫기").GetComponent<Button>();
            MoveTrainingRect((RectTransform)close.transform, tacticalTrainingContent, 474, 103, 46, 43);
            ConfigureTrainingCaption(close, "×", 23);

            for (int index = 0; index < trainingTabs.Length; index++)
            {
                Button tab = trainingTabs[index];
                MoveTrainingRect((RectTransform)tab.transform, tacticalTrainingContent, 36 + index * 250, 181, 243, 51);
                ConfigureTrainingCaption(tab, index == (int)ElementGroup.Nature ? "자연 원소" : "에너지 원소", 24);
            }

            var groupCells = new int[trainingTabs.Length];
            for (int index = 0; index < train.Length; index++)
            {
                Button button = train[index];
                var hitArea = (LegionUiFrame)button.targetGraphic;
                hitArea.color = Color.clear;
                hitArea.Style(0, 0, Color.clear);
                hitArea.raycastTarget = true;
                hitArea.canvasRenderer.cullTransparentMesh = false;
                int cell = groupCells[(int)gameRules.Elements[index].Group]++;
                MoveTrainingRect((RectTransform)button.transform, tacticalTrainingContent,
                    (cell < 4 ? 37 + cell * 123 : 68 + (cell - 4) * 150), 253 + cell / 4 * 128, 116, 128);
                Image icon = button.transform.Find("Element icon").GetComponent<Image>();
                MoveTrainingRect(icon.rectTransform, button.transform, 26, 5, 64, 64);
                icon.rectTransform.pivot = Vector2.one * .5f;
                icon.rectTransform.anchoredPosition = new Vector2(58, -37);
                button.targetGraphic = icon;
                TMP_Text label = labels[index];
                MoveTrainingRect(label.rectTransform, button.transform, 0, 73, 116, 32);
                label.font = ui.Font;
                label.fontSize = 22;
                label.enableAutoSizing = false;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                trainingPrices[index] = BuildTrainingPrice(ui, button.transform, y: 105, width: 116,
                    height: 23, fontSize: 16, iconSize: 18, tint: TrainingGold);
            }

            composition.gameObject.SetActive(false);
            trainingProgress.parent.gameObject.SetActive(false);
            Color32 divider = new Color32(99, 83, 62, 255);
            foreach (int y in new[] { 513, 614, 750 })
                ObservatoryUi.Panel(tacticalTrainingContent, "Divider", 36, y, 492, 1, divider);
            trainingStats = ObservatoryUi.Rect(tacticalTrainingContent, "Training stats", 36, 519, 492, 89);
            trainingDetailEmblem = ui.Icon(trainingStats, "Selected emblem", null, 8, 9, 72, 72);
            trainingPowerValue = BuildTrainingStat(ui, 104, "Power", TacticalGlyph.Attack, out trainingAttackGlyph);
            trainingHealGlyph = TacticalUiGlyph.Add(trainingAttackGlyph.parent, "Healing", TacticalGlyph.Health, 10, 13, 32, 31, new Color32(138, 220, 175, 255));
            trainingRangeValue = BuildTrainingStat(ui, 237, "Range", TacticalGlyph.Range, out _);
            trainingHealthValue = BuildTrainingStat(ui, 369, "Health", TacticalGlyph.Health, out _);
            trainingUnitTime = ui.Label(tacticalTrainingContent, "Time per unit", "", 18, 143, 624, 382, 38, TrainingMuted);
            trainingUnitTime.alignment = TextAlignmentOptions.MidlineRight;
            for (int lane = 0; lane < trainingLaneBars.Length; lane++)
            {
                // 원소당 양성 시간 줄 아래에 응집로·점화로 진행을 한 줄씩 쌓는다.
                float top = 662 + lane * 44;
                RectTransform row = ObservatoryUi.Rect(tacticalTrainingContent, lane == 0 ? "Nature forge progress" : "Energy forge progress", 36, top, 492, 44);
                trainingLaneEmblems[lane] = ui.Icon(row, "Active emblem", null, 4, 2, 40, 40);
                trainingLaneCaptions[lane] = ui.Label(row, "Training status", "", 17, 54, 0, 260, 24, TrainingGold);
                trainingLaneRemaining[lane] = ui.Label(row, "Time remaining", "", 17, 320, 0, 172, 24, TrainingPaper);
                trainingLaneRemaining[lane].alignment = TextAlignmentOptions.MidlineRight;
                RectTransform track = ObservatoryUi.Panel(row, "Progress bar", 54, 27, 438, 13, TrainingCard);
                track.GetComponent<LegionUiFrame>().Style(6.5f, 1.2f, TrainingBronze);
                // 진행률 0에서 끝점이 밖으로 나가지 않도록 양쪽에 여백을 둔다.
                trainingLaneBars[lane] = ObservatoryUi.Panel(track, "Training progress", 7, 4, 0, 5, new Color32(244, 191, 110, 255));
                trainingLaneTips[lane] = ObservatoryUi.Panel(track, "Progress tip", 0, 0, 8, 8, TrainingGold);
                trainingLaneTips[lane].pivot = Vector2.one * .5f;
                trainingLaneTips[lane].localRotation = Quaternion.Euler(0, 0, 45);
            }

            MoveTrainingRect((RectTransform)trainingQueueScroll.transform, tacticalTrainingContent, 41, 761, 485, 123);
            trainingQueueScroll.GetComponent<Image>().color = Color.clear;
            var scrollbar = trainingQueueScroll.verticalScrollbar;
            scrollbar.GetComponent<Image>().color = TrainingCard;
            scrollbar.targetGraphic.color = TrainingBronze;
            MoveTrainingRect(trainingQueue.rectTransform, trainingQueueScroll.content, 0, 0, 460, 30);
            trainingQueue.fontSize = 23;
            trainingQueue.color = TrainingMuted;
        }

        private TMP_Text BuildTrainingStat(ObservatoryUi ui, float x, string name, TacticalGlyph glyph, out RectTransform symbol)
        {
            RectTransform box = ObservatoryUi.Panel(trainingStats, name, x, 16, 121, 57, TrainingCard);
            box.GetComponent<LegionUiFrame>().Style(7, 1, TrainingBronze);
            symbol = TacticalUiGlyph.Add(box, "Symbol", glyph, 10, 13, 32, 31, TrainingGold);
            var value = ui.Label(box, "Value", "", 27, 48, 0, 61, 57, TrainingPaper);
            value.enableAutoSizing = true;
            value.fontSizeMin = 18;
            value.fontSizeMax = 27;
            value.alignment = TextAlignmentOptions.MidlineRight;
            return value;
        }

        private void RefreshTacticalTrainingDetails(int shown, double seconds)
        {
            bool valid = shown >= 0 && shown < rules.Elements.Count && observation != null;
            trainingStats.gameObject.SetActive(valid);
            int selected = lastTrainingChoice[(int)trainingGroup];
            int crest = selected >= 0 ? selected : observation?.MainElement ?? -1;
            trainingCrest.enabled = crest >= 0 && crest < rules.Elements.Count;
            if (trainingCrest.enabled) trainingCrest.sprite = TrainingEmblem(crest);
            if (!valid)
            {
                trainingUnitTime.text = "원소 선택";
                return;
            }
            var (heals, power, range) = TrainingCombatValues(rules, observation, shown);
            trainingDetailEmblem.sprite = trainingPortraits[shown];
            trainingAttackGlyph.gameObject.SetActive(!heals);
            trainingHealGlyph.gameObject.SetActive(heals);
            trainingPowerValue.text = $"{power:0.##}";
            trainingRangeValue.text = $"{range:0.##}m";
            trainingHealthValue.text = $"{rules.Elements[shown].Hp:0.##}";
            trainingUnitTime.text = heals ? $"회복량 · 회복 거리   {seconds:0.#}초/기" : $"{seconds:0.#}초/기";
        }

        private void RefreshTacticalTrainingProgress(GameplayFrame frame)
        {
            for (int index = 0; index < trainingLaneBars.Length; index++)
            {
                TrainingLaneView lane = frame.TrainingLanes[index];
                bool active = lane.Element >= 0 && lane.Element < train.Length;
                string forge = index == (int)ElementGroup.Nature ? "응집로" : "점화로";
                trainingLaneEmblems[index].enabled = active;
                trainingLaneTips[index].gameObject.SetActive(active);
                trainingLaneCaptions[index].text = active ? $"{forge} · {names[lane.Element]}" : $"{forge} · 양성 대기";
                float width = (((RectTransform)trainingLaneBars[index].parent).sizeDelta.x - 14) * TrainingAmount(frame.Tick, lane);
                trainingLaneBars[index].sizeDelta = new Vector2(width, 5);
                trainingLaneTips[index].anchoredPosition = new Vector2(7 + width, -6.5f);
                if (active)
                {
                    trainingLaneEmblems[index].sprite = trainingPortraits[lane.Element];
                    double seconds = Math.Max(0, lane.EndTick - frame.Tick) * rules.DeltaTime;
                    trainingLaneRemaining[index].text = $"{seconds:0.#}초";
                }
                else trainingLaneRemaining[index].text = string.Empty;
            }
        }

        private static void MoveTrainingRect(RectTransform rect, Transform parent, float x, float y, float width, float height)
        {
            if (rect.parent != parent) rect.SetParent(parent, false);
            ObservatoryUi.Place(rect, Vector2.up, new Vector2(x, -y), new Vector2(width, height));
        }

        private void ConfigureTrainingCaption(Button button, string text, float size)
        {
            var label = button.GetComponentInChildren<TMP_Text>();
            ObservatoryUi.Fill(label.rectTransform);
            label.text = text;
            label.fontSize = size;
            StyleTacticalTrainingButton(button, false);
        }

        private void StyleTacticalTrainingButton(Button button, bool selected)
        {
            if (button.targetGraphic is LegionUiFrame frame)
            {
                frame.color = selected ? TrainingSelected : TrainingCard;
                frame.Style(7, selected ? 1.8f : 1f, selected ? TrainingGold : TrainingBronze);
            }
            else if (button.targetGraphic is Image emblem)
            {
                emblem.color = selected ? Color.white : new Color(.84f, .82f, .78f);
                emblem.rectTransform.localScale = Vector3.one * (selected ? 1.16f : .88f);
            }
            var caption = button.GetComponentInChildren<TMP_Text>(true);
            if (caption != null)
            {
                caption.color = selected ? TrainingGold : TrainingPaper;
                caption.fontStyle = selected ? FontStyles.Bold : FontStyles.Normal;
            }
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = colors.selectedColor = new Color32(255, 236, 205, 255);
            colors.pressedColor = new Color32(221, 195, 154, 255);
            colors.disabledColor = new Color32(151, 144, 135, 240);
            button.colors = colors;
        }
    }
}
