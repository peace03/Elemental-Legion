using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ElementalLegion.Shared.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>시험 전장의 상성 그래프와 공격자·방어자 순서의 피해 배율표를 구성한다.</summary>
    internal sealed partial class ClientScreen
    {
        private TacticalMatchupGraph tacticalGraph;

        private void BuildTacticalMatchups(GameRules rules, GameDataDocument document, string[] names)
        {
            matchups = TacticalWindow("Element matchups");
            ui.Label(matchups, "Heading", "원소 도감", 34, 32, 16, 640, 52, TacticalText);
            matchupBack = TacticalButton(matchups, "돌아가기", 1028, 22, 139, 39, () => CloseMatchups());
            ObservatoryUi.Panel(matchups, "Header left", 32, 75, 559, 1, TacticalRule);
            ObservatoryUi.Panel(matchups, "Header right", 609, 75, 559, 1, TacticalRule);
            var diamond = ObservatoryUi.Panel(matchups, "Header diamond", 598, 72, 4.5f, 4.5f, TacticalGold);
            diamond.localRotation = Quaternion.Euler(0, 0, -45);

            RectTransform graph = ObservatoryUi.Rect(matchups, "Matchup graph", 0, 0, 1200, 672);
            tacticalGraph = graph.gameObject.AddComponent<TacticalMatchupGraph>();
            tacticalGraph.Build(ui, rules, document, names, tacticalMainElement,
                TacticalText, TacticalMuted, TacticalTeal, TacticalSalmon, TacticalGold, TacticalRule);
            RectTransform table = ObservatoryUi.Rect(matchups, "Damage matrix", 0, 0, 1200, 672);
            RectTransform elementsTab = ObservatoryUi.Rect(matchups, "Codex elements", 32, 147, 1136, 513);
            RectTransform synergyTab = ObservatoryUi.Rect(matchups, "Codex synergies", 32, 147, 1136, 513);
            var palette = new ElementCodex.Palette(TacticalText, TacticalMuted, TacticalTeal, TacticalGold, new Color32(37, 40, 41, 255));
            ElementCodex.BuildElements(ui, elementsTab, rules, names, 1136, 513, palette);
            ElementCodex.BuildSynergies(ui, synergyTab, rules, names, 1136, 513, palette);
            RectTransform[] pages = { elementsTab, synergyTab, graph, table };
            string[] titles = { "원소", "시너지", "상성 그래프", "피해 배율표" };
            var tabs = new Button[pages.Length];
            TMP_Text hint = ui.Label(matchups, "Matchup directions", "", 16, 664, 91, 504, 39, TacticalMuted);
            hint.alignment = TextAlignmentOptions.MidlineRight;
            bool matrixBuilt = false;
            void Show(int shown)
            {
                for (int index = 0; index < pages.Length; index++)
                {
                    pages[index].gameObject.SetActive(index == shown);
                    StyleTacticalButton(tabs[index], index == shown);
                }
                if (shown == 3 && !matrixBuilt)
                {
                    BuildTacticalMatrix(table, rules, names);
                    matrixBuilt = true;
                }
                hint.text = shown switch
                {
                    0 => "원소별 전투 수치  ·  gamedata.json 기준",
                    1 => "같은 분대에 조합 원소가 있으면 발동",
                    2 => "같은 계열은 유리한 공격만 표시   ·   공격 → 방어",
                    _ => "행은 공격 원소  ·  열은 방어 원소"
                };
            }
            for (int index = 0; index < pages.Length; index++)
            {
                int page = index;
                tabs[index] = TacticalButton(matchups, titles[index], 32 + index * 158, 91, 148, 39, () => Show(page));
            }
            Show(0);
        }

        internal static string DamageRatio(float value)
            => "×" + value.ToString("R", CultureInfo.InvariantCulture);

        private void BuildTacticalMatrix(RectTransform table, GameRules rules, string[] names)
        {
            const float left = 32, start = 161, right = 1168, top = 208, bottom = 621;
            var indices = Enumerable.Range(0, names.Length).OrderBy(i => rules.Elements[i].Group).ToArray();
            float columnWidth = (right - start) / indices.Length;
            float rowHeight = (bottom - top) / indices.Length;
            int natureCount = indices.Count(i => rules.Elements[i].Group == ElementGroup.Nature);
            float division = start + natureCount * columnWidth;

            void Band(string title, float x, float width, Color color)
            {
                MatrixFill(table, title, x, 147, width, 26, color);
                ui.Label(table, title, title, 16, x, 147, width, 26, TacticalGold).alignment = TextAlignmentOptions.Center;
            }
            Band("자연 원소", start, division - start, new Color32(42, 45, 41, 255));
            Band("에너지 원소", division, right - division, new Color32(44, 42, 43, 255));
            MatrixFill(table, "Column background", left, 174, right - left, 33, new Color32(39, 41, 42, 255));
            ui.Label(table, "Axes", "공격 ↓   방어 →", 16, left + 9, 174, start - left - 10, 33, TacticalGold);
            var multipliers = new SortedSet<float>();
            for (int row = 0; row < indices.Length; row++)
            {
                int attacker = indices[row];
                string name = names[attacker];
                Sprite sprite = ui.Art.Element(rules.Elements[attacker].Id);
                float x = start + row * columnWidth, y = top + row * rowHeight;
                TMP_Text header = ui.Label(table, "Defender", name, 16, x, 174, columnWidth, 33, TacticalText);
                header.alignment = TextAlignmentOptions.Center;
                header.enableAutoSizing = true;
                header.fontSizeMin = 12;
                header.fontSizeMax = 16;
                header.textWrappingMode = TextWrappingModes.NoWrap;
                MatrixFill(table, "Attacker row", left, y, right - left, rowHeight - .5f,
                    row % 2 == 0 ? new Color32(37, 40, 41, 255) : new Color32(32, 36, 37, 255));
                ui.Icon(table, "Attacker icon", sprite, left + 9, y + (rowHeight - 24) / 2, 24, 24);
                ui.Label(table, "Attacker", name, 16, left + 42, y, start - left - 42, rowHeight, TacticalText);
                for (int column = 0; column < indices.Length; column++)
                {
                    float ratio = rules.Matchup(attacker, indices[column]);
                    multipliers.Add(ratio);
                    string damage = DamageRatio(ratio);
                    TMP_Text cell = ui.Label(table, "Damage multiplier", damage, 16, start + column * columnWidth,
                        y, columnWidth, rowHeight, MatrixTint(ratio));
                    cell.alignment = TextAlignmentOptions.Center;
                    if (damage.Length > 6)
                    {
                        cell.enableAutoSizing = true;
                        cell.fontSizeMin = 10;
                        cell.fontSizeMax = 16;
                        cell.textWrappingMode = TextWrappingModes.NoWrap;
                    }
                }
            }
            for (int i = 0; i <= indices.Length; i++)
            {
                bool groupBoundary = i == natureCount;
                float y = groupBoundary ? 147 : 174;
                MatrixFill(table, "Column divider", start + i * columnWidth, y, groupBoundary ? 1 : .65f, bottom - y,
                    groupBoundary || i == 0 ? TacticalRule : new Color32(57, 59, 56, 255));
            }
            foreach (float y in new[] { 174f, 207f, top + natureCount * rowHeight, bottom })
                MatrixFill(table, "Row divider", left, y, right - left, .85f, TacticalRule);

            float legendX = left;
            float legendStep = Mathf.Min(198, (right - left) / multipliers.Count);
            foreach (float ratio in multipliers.OrderBy(r => r > 1 ? 0 : r < 1 ? 1 : 2))
            {
                string caption = ratio > 1 ? "공격 유리" : ratio < 1 ? "공격 불리" : "기본 피해";
                ui.Label(table, "Legend", DamageRatio(ratio) + "  " + caption, 16, legendX, 629, legendStep - 5, 31, MatrixTint(ratio));
                legendX += legendStep;
            }
        }

        private static Color MatrixTint(float ratio)
            => ratio > 1 ? TacticalTeal : ratio < 1 ? TacticalSalmon : TacticalMuted;

        private static void MatrixFill(RectTransform parent, string name, float x, float y, float width, float height, Color tint)
        {
            var image = ObservatoryUi.Rect(parent, name, x, y, width, height).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = tint;
        }
    }
}
