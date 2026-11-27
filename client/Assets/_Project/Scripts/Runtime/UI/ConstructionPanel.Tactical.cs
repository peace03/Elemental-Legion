using System;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    internal sealed partial class ConstructionPanel
    {
        private const float TacticalWidth = 430;
        private const float TacticalHeight = 600;
        private static readonly Color Paper = new Color32(245, 235, 216, 255);
        private static readonly Color PaleGold = new Color32(243, 211, 143, 255);
        private static readonly Color SoftGold = new Color32(207, 171, 103, 255);
        private static readonly Color DetailMuted = new Color32(195, 183, 163, 255);
        private static readonly Color CardEdge = new Color32(128, 109, 76, 255);
        private static readonly Color CardFill = new Color32(36, 34, 31, 255);
        private static readonly Color DetailFill = new Color32(39, 37, 33, 255);
        private static readonly string[] NatureChipOrder = { "earth", "ice", "fire", "smoke", "water", "wind", "lightning" };
        private readonly int[] tacticalElementSelection = new int[2];
        private readonly Button[][] tacticalElements = new Button[2][];
        private readonly RectTransform[] tacticalElementRows = new RectTransform[2];
        private readonly TMP_Text[] tacticalCosts = new TMP_Text[Kinds.Length];
        private readonly TMP_Text[] tacticalLocks = new TMP_Text[Kinds.Length];
        private readonly RectTransform[] tacticalLockIcons = new RectTransform[Kinds.Length];
        private readonly RectTransform[] tacticalInstalled = new RectTransform[Kinds.Length];
        private readonly RectTransform[] tacticalStats = new RectTransform[4];
        private readonly TMP_Text[] tacticalValues = new TMP_Text[4];
        private RectTransform tacticalContent, tacticalDetail;
        private TMP_Text tacticalBase, tacticalSlots, tacticalBalance;
        private TMP_Text tacticalName, tacticalElementTip;
        private Button hoveredElementChip;
        private Image tacticalFacility;

        private void BuildTacticalLayout(string[] names)
        {
            panel.GetComponent<Image>().enabled = false;
            RectTransform surface = ObservatoryUi.Rect(panel, "Construction frame", 0, 0, 0, 0);
            ObservatoryUi.Fill(surface);
            var frame = surface.gameObject.AddComponent<TacticalHudFrame>();
            frame.Configure(new Color32(24, 23, 22, 250), 5);
            frame.Style(5, 1f, PaleGold);
            frame.UseShape(TacticalFrameKind.ConstructionWindow);
            tacticalContent = ObservatoryUi.Rect(panel, "Construction design", 0, 0, TacticalWidth, TacticalHeight);

            MoveTactical(heading.rectTransform, tacticalContent, 25, 11, 320, 42);
            heading.fontSize = 30;
            heading.color = Paper;
            MoveTactical((RectTransform)close.transform, tacticalContent, 378, 17, 30, 29);
            close.GetComponentInChildren<TMP_Text>().fontSize = 18;
            StyleTacticalButton(close, DetailFill, CardEdge, 5);
            TacticalDivider(62, true);
            TacticalUiGlyph.Add(tacticalContent, "Base icon", TacticalGlyph.Base, 34, 70, 30, 29, PaleGold);
            tacticalBase = TacticalLabel(tacticalContent, "Base level", "", 20, 72, 66, 67, 36);
            ObservatoryUi.Panel(tacticalContent, "Status divider", 142, 72, 1, 25, CardEdge);
            TacticalUiGlyph.Add(tacticalContent, "Satellite icon", TacticalGlyph.Satellite, 157, 69, 40, 30, PaleGold);
            tacticalSlots = TacticalLabel(tacticalContent, "Tower slots", "", 20, 203, 66, 80, 36);
            ObservatoryUi.Panel(tacticalContent, "Status divider", 290, 72, 1, 25, CardEdge);
            TacticalUiGlyph.Add(tacticalContent, "Core icon", TacticalGlyph.Core, 310, 73, 23, 23, PaleGold);
            tacticalBalance = TacticalLabel(tacticalContent, "Available cores", "", 20, 342, 66, 70, 36, PaleGold);
            tacticalBalance.enableAutoSizing = true;
            tacticalBalance.fontSizeMin = 12;
            tacticalBalance.fontSizeMax = 20;
            TacticalDivider(108);
            for (int index = 0; index < Kinds.Length; index++) BuildTacticalCard(index);

            TacticalDivider(367, true);
            tacticalDetail = ObservatoryUi.Rect(tacticalContent, "Facility details", 0, 0, TacticalWidth, TacticalHeight);
            tacticalFacility = ui.Icon(tacticalDetail, "Selected facility icon", null, 24, 369, 58, 57);
            tacticalName = TacticalLabel(tacticalDetail, "Selected facility name", "", 23, 93, 372, 312, 44);
            MoveTactical(detail.rectTransform, tacticalContent, 94, 407, 315, 18);
            detail.fontSize = 14;
            detail.color = DetailMuted;
            string[] stats = { "건설 비용", "건설 시간", "사거리", "공격력" };
            TacticalGlyph[] glyphs = { TacticalGlyph.Core, TacticalGlyph.Time, TacticalGlyph.Range, TacticalGlyph.Attack };
            for (int index = 0; index < stats.Length; index++)
            {
                RectTransform stat = tacticalStats[index] = ObservatoryUi.Panel(
                    tacticalDetail, stats[index], 21 + index * 98, 428, 93, 45, DetailFill);
                stat.GetComponent<LegionUiFrame>().Style(5, .9f, CardEdge);
                TacticalUiGlyph.Add(stat, stats[index] + " 아이콘", glyphs[index], 9, 10, 25, 25, PaleGold);
                tacticalValues[index] = TacticalLabel(stat, "Stat value", "", 20, 36, 0, 53, 45);
                tacticalValues[index].alignment = TextAlignmentOptions.Center;
            }
            for (int group = 0; group < towerElements.Length; group++) BuildTacticalElementRow(group, names);
            tacticalElementTip = TacticalLabel(tacticalContent, "Element hover name", "", 14, 21, 518, 388, 22, PaleGold);
            tacticalElementTip.alignment = TextAlignmentOptions.Center;
            MoveTactical((RectTransform)cancel.transform, tacticalContent, 21, 539, 388, 42);
            ObservatoryUi.Fill(cancelLabel.rectTransform);
            cancelLabel.fontSize = 22;
            StyleTacticalButton(cancel, new Color32(72, 57, 36, 255), PaleGold, 6);
            MoveTactical(status.rectTransform, tacticalContent, 21, 517, 388, 22);
            status.fontSize = 14;
            status.color = PaleGold;
            SetTacticalHeader(0, 0, 0, 0);
            for (int index = 0; index < Kinds.Length; index++)
            {
                build[index].interactable = false;
                SetTacticalCard(index, rules.BuildingCost(Kinds[index]), false, 0, false, false);
            }
            RefreshTacticalDetail();
        }

        private void BuildTacticalCard(int index)
        {
            Button card = build[index];
            MoveTactical((RectTransform)card.transform, tacticalContent, 21 + index % 2 * 198, 117 + index / 2 * 84, 190, 77);
            MoveTactical(facilityIcons[index].rectTransform, card.transform, 0, -4, 91, 85);
            buildLabels[index].enabled = false;
            TacticalUiGlyph.Add(card.transform, "Price icon", TacticalGlyph.Core, 94, 27, 20, 20, PaleGold);
            tacticalCosts[index] = TacticalLabel(card.transform, "Facility cost", "", 20, 120, 17, 66, 39);
            tacticalLocks[index] = TacticalLabel(card.transform, "Facility availability", "", 16, 125, 49, 61, 23, PaleGold);
            tacticalLockIcons[index] = BuildTacticalLock(card.transform);
            var mark = tacticalInstalled[index] = ObservatoryUi.Rect(card.transform, "Installed check", 151, 48, 26, 23);
            RectTransform shortStroke = ObservatoryUi.Panel(mark, "Check left", 0, 10, 10, 2.5f, PaleGold);
            shortStroke.localRotation = Quaternion.Euler(0, 0, -44);
            RectTransform longStroke = ObservatoryUi.Panel(mark, "Check right", 7, 17, 21, 2.5f, PaleGold);
            longStroke.localRotation = Quaternion.Euler(0, 0, 48);
        }

        private void BuildTacticalElementRow(int group, string[] names)
        {
            int[] elements = towerElements[group];
            RectTransform row = tacticalElementRows[group] = ObservatoryUi.Rect(tacticalContent, "Tower elements", 21, 480, 388, 37);
            Button[] chips = tacticalElements[group] = new Button[elements.Length];
            int[] displayOrder = new int[elements.Length];
            for (int index = 0; index < displayOrder.Length; index++) displayOrder[index] = index;
            if (group == (int)ElementGroup.Nature)
                Array.Sort(displayOrder, (left, right) => ChipOrder(left).CompareTo(ChipOrder(right)));
            float step = 393f / Mathf.Max(1, elements.Length);
            for (int position = 0; position < displayOrder.Length; position++)
            {
                int index = displayOrder[position];
                int element = elements[index];
                string id = rules.Elements[element].Id;
                float width = step - 5;
                Button chip = chips[index] = ui.Button(row, names[element], position * step, 0, width, 37, () =>
                {
                    tacticalElementSelection[group] = index;
                    RefreshDetail();
                });
                chip.name = $"위성 원소 {names[element]}";
                float iconSize = Mathf.Min(34, width - 4);
                ui.Icon(chip.transform, "Element icon", ui.Art.Element(id), (width - iconSize) * .5f, (37 - iconSize) * .5f, iconSize, iconSize);
                chip.GetComponentInChildren<TMP_Text>().enabled = false;
            }
            int ChipOrder(int index)
            {
                int order = Array.IndexOf(NatureChipOrder, rules.Elements[elements[index]].Id);
                return order >= 0 ? order : NatureChipOrder.Length + index;
            }
        }

        private void LayoutTactical(float width, float height, Vector2 offset)
        {
            float scale = Mathf.Max(.001f, Mathf.Min(width / TacticalWidth, height / TacticalHeight));
            ObservatoryUi.Place(panel, Vector2.one, offset, new Vector2(TacticalWidth, TacticalHeight) * scale);
            tacticalContent.localScale = new Vector3(scale, scale, 1);
        }

        private void SetTacticalHeader(int level, int towers, int slots, long balance)
        {
            tacticalBase.text = level > 0 ? $"Lv. {level}" : "–";
            tacticalSlots.text = level > 0 ? $"{towers} / {slots}" : "–";
            tacticalBalance.text = level > 0 ? balance.ToString() : "–";
        }

        private void SetTacticalCard(int index, int cost, bool locked, int unlockLevel, bool installed, bool lacksCores)
        {
            tacticalCosts[index].text = cost.ToString();
            tacticalCosts[index].color = lacksCores ? new Color32(241, 155, 119, 255) : Paper;
            tacticalLocks[index].text = unlockLevel > 0 ? $"Lv. {unlockLevel}" : string.Empty;
            tacticalLockIcons[index].gameObject.SetActive(locked);
            tacticalInstalled[index].gameObject.SetActive(installed);
        }

        private static RectTransform BuildTacticalLock(Transform parent)
        {
            RectTransform icon = ObservatoryUi.Rect(parent, "Facility lock", 109, 52, 13, 16);
            var shackle = ObservatoryUi.Rect(icon, "Lock shackle", 3, 0, 7, 10).gameObject.AddComponent<LegionUiFrame>();
            shackle.color = Color.clear;
            shackle.raycastTarget = false;
            shackle.Style(2, 1.4f, PaleGold);
            var body = ObservatoryUi.Rect(icon, "Lock body", 1, 6, 11, 9).gameObject.AddComponent<LegionUiFrame>();
            body.color = CardFill;
            body.raycastTarget = false;
            body.Style(1, 1.4f, PaleGold);
            return icon;
        }

        private void RefreshTacticalDetail()
        {
            for (int index = 0; index < Kinds.Length; index++)
            {
                bool active = chosen == Kinds[index];
                StyleTacticalButton(build[index], active ? new Color32(68, 55, 38, 255) : CardFill,
                    active ? PaleGold : CardEdge, 6, active);
                bool available = build[index].interactable && availability[index] == null;
                facilityIcons[index].color = available || tacticalInstalled[index].gameObject.activeSelf
                    ? Color.white : new Color32(192, 187, 181, 242);
            }
            BuildingKind? shown = selected ?? hovered ?? chosen;
            bool hasFacility = shown.HasValue;
            tacticalDetail.gameObject.SetActive(hasFacility);
            int group = -1;
            bool showHoverDescription = false;
            if (hasFacility)
            {
                BuildingKind kind = shown.Value;
                int facility = Array.IndexOf(Kinds, kind);
                tacticalFacility.sprite = facilityIcons[facility].sprite;
                tacticalName.text = BuildingTooltip.Name(kind);
                string reason = availability[facility];
                detail.text = reason ?? string.Empty;
                tacticalValues[0].text = rules.BuildingCost(kind).ToString();
                tacticalValues[1].text = $"{rules.BuildingConstructionSeconds(kind):0.##}초";
                int element = SelectedTowerElement(kind);
                bool tower = element >= 0;
                tacticalStats[2].gameObject.SetActive(tower);
                tacticalStats[3].gameObject.SetActive(tower);
                if (tower)
                {
                    rules.GetTowerCombatStats(kind, element, FacilityUpgradeBranch.None, 0, out float range, out float damage);
                    tacticalValues[2].text = $"{range:0.##}m";
                    tacticalValues[3].text = $"{damage:0.##}";
                    if (chosen == kind) group = kind == BuildingKind.NatureTower ? (int)ElementGroup.Nature : (int)ElementGroup.Energy;
                }
                showHoverDescription = hovered == kind && !selected.HasValue && group < 0;
                if (showHoverDescription)
                {
                    string function = BuildingTooltip.Function(rules, kind);
                    detail.text = reason == null ? function : $"{reason}\n{function}";
                }
            }
            else detail.text = "시설을 선택하세요.";
            if (showHoverDescription)
                MoveTactical(detail.rectTransform, tacticalContent, 21, 476, 388, 41);
            else
                MoveTactical(detail.rectTransform, tacticalContent, hasFacility ? 94 : 21, hasFacility ? 406 : 378, hasFacility ? 314 : 388, 20);
            for (int index = 0; index < tacticalElementRows.Length; index++)
                tacticalElementRows[index].gameObject.SetActive(index == group);
            if (group < 0) return;
            Button[] chips = tacticalElements[group];
            for (int index = 0; index < chips.Length; index++)
            {
                bool active = index == tacticalElementSelection[group];
                StyleTacticalButton(chips[index], active ? new Color32(33, 62, 66, 255) : DetailFill,
                    active ? PaleGold : CardEdge, 5, active);
            }
        }

        private void UpdateTacticalElementTip(Transform target)
        {
            // 위성을 배치하는 동안 원소 칩에 커서를 올리면 안내 대신 원소 이름을 보여 준다.
            Button chip = null;
            if (target != null && (selected.HasValue || string.IsNullOrEmpty(status.text)))
            {
                for (int group = 0; group < tacticalElementRows.Length; group++)
                {
                    if (!tacticalElementRows[group].gameObject.activeSelf || !target.IsChildOf(tacticalElementRows[group])) continue;
                    chip = target.GetComponentInParent<Button>();
                    break;
                }
            }
            if (chip == hoveredElementChip) return;
            hoveredElementChip = chip;
            tacticalElementTip.text = chip == null ? string.Empty : chip.GetComponentInChildren<TMP_Text>().text;
            status.enabled = chip == null;
        }

        private TMP_Text TacticalLabel(Transform parent, string name, string value, float size,
            float x, float y, float width, float height, Color? color = null)
            => ui.Label(parent, name, value, size, x, y, width, height, color ?? Paper);

        private void TacticalDivider(float y, bool ornament = false)
        {
            ObservatoryUi.Panel(tacticalContent, "Divider", 21, y, 388, 1, CardEdge);
            if (!ornament) return;
            RectTransform mark = ObservatoryUi.Panel(tacticalContent, "Divider ornament", 214, y - 1.5f, 4, 4, SoftGold);
            mark.localRotation = Quaternion.Euler(0, 0, 45);
        }

        private void StyleTacticalButton(Button button, Color fill, Color edge, float cut, bool selected = false)
        {
            var frame = (LegionUiFrame)button.targetGraphic;
            frame.color = fill;
            frame.Style(cut, selected ? 2.1f : 1, edge);
            var colors = button.colors;
            colors.highlightedColor = new Color32(255, 237, 204, 255);
            colors.selectedColor = new Color32(255, 237, 204, 255);
            colors.pressedColor = new Color32(224, 202, 166, 255);
            colors.disabledColor = new Color32(168, 163, 154, 247);
            colors.fadeDuration = ui.ReduceMotion ? 0f : .1f;
            button.colors = colors;
        }

        private static void MoveTactical(RectTransform rect, Transform parent, float x, float y, float width, float height)
        {
            if (rect.parent != parent) rect.SetParent(parent, false);
            ObservatoryUi.Place(rect, Vector2.up, new Vector2(x, -y), new Vector2(width, height));
        }
    }
}
