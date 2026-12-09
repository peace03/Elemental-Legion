using System.Text;
using ElementalLegion.Shared.Data;
using TMPro;
using UnityEngine;

namespace ElementalLegion.Client.UI
{
    /// <summary>
    /// 원소 도감의 원소 탭과 시너지 탭을 그린다. 수치는 모두 <see cref="GameRules"/>에서 읽으므로 gamedata.json을 바꾸면
    /// 도감도 함께 바뀐다. 메인 메뉴·전장 현황판·튜토리얼 시너지 패널이 같은 내용을 공유한다.
    /// </summary>
    internal static class ElementCodex
    {
        /// <summary>도감 표에서 쓰는 글자색 묶음이다. 화면 테마마다 다른 색을 넘긴다.</summary>
        internal readonly struct Palette
        {
            internal readonly Color Text, Muted, Accent, Gold, Stripe;

            internal Palette(Color text, Color muted, Color accent, Color gold, Color stripe)
            {
                Text = text;
                Muted = muted;
                Accent = accent;
                Gold = gold;
                Stripe = stripe;
            }
        }

        internal static Palette Default => new Palette(ObservatoryUi.TextColor, ObservatoryUi.Muted, ObservatoryUi.Accent,
            ObservatoryUi.Gold, ObservatoryUi.Raised);

        internal static string RoleName(UnitRole role) => role switch
        {
            UnitRole.Melee => "근접",
            UnitRole.Mid => "중거리",
            _ => "원거리"
        };

        internal static string GroupName(ElementGroup group) => group == ElementGroup.Nature ? "자연" : "에너지";

        internal static string StatusName(StatusKind status) => status switch
        {
            StatusKind.Wet => "젖음",
            StatusKind.Chill => "냉기",
            StatusKind.Burn => "화상",
            StatusKind.Radiation => "방사선",
            StatusKind.Smoke => "연막",
            _ => ""
        };

        /// <summary>시너지 조합 원소 이름을 "물 + 번개"처럼 잇는다.</summary>
        internal static string Combination(ReactionDefinition reaction, string[] names)
        {
            var text = new StringBuilder();
            for (int index = 0; index < names.Length; index++)
            {
                if ((reaction.RequiredMask & (1UL << index)) == 0) continue;
                if (text.Length > 0) text.Append(" + ");
                text.Append(names[index]);
            }
            return text.ToString();
        }

        /// <summary>시너지가 언제 터지는지 한 줄로 설명한다.</summary>
        internal static string Condition(ReactionDefinition reaction, string[] names)
        {
            string trigger = Name(names, reaction.Trigger);
            if (reaction.PreviousHitElement >= 0)
                return $"{Name(names, reaction.PreviousHitElement)}에 맞은 뒤 {reaction.Window:0.##}초 안에 {trigger}이(가) 공격";
            return $"{StatusName(reaction.Status)} 상태인 적을 {trigger}이(가) 공격";
        }

        /// <summary>시너지 효과를 수치와 함께 설명한다.</summary>
        internal static string Effect(ReactionDefinition reaction) => reaction.Behavior switch
        {
            ReactionBehavior.Amplify when reaction.ChainBonus > 0 =>
                $"피해 ×{reaction.DamageMultiplier:0.##}, 연쇄 반경 +{reaction.ChainBonus:0.##}m",
            ReactionBehavior.Amplify => $"피해 ×{reaction.DamageMultiplier:0.##}",
            ReactionBehavior.Slow => $"{reaction.Duration:0.##}초 동안 공격 속도 {Mathf.Abs(reaction.SpeedDebuff):0.#%} 감소",
            ReactionBehavior.Zone when reaction.DamagePerSecond > 0 =>
                $"반경 {reaction.Radius:0.##}m 구역 {reaction.Duration:0.##}초 · 초당 {reaction.DamagePerSecond:0.##} 피해, 사거리 {Mathf.Abs(reaction.RangeDebuff):0.#%} 감소",
            ReactionBehavior.Zone =>
                $"반경 {reaction.Radius:0.##}m 구역 {reaction.Duration:0.##}초 · 적 사거리 {Mathf.Abs(reaction.RangeDebuff):0.#%} 감소",
            ReactionBehavior.Spread => $"화상을 반경 {reaction.Radius:0.##}m 안의 적에게 옮김",
            _ => $"반경 {reaction.Radius:0.##}m 폭발 · {reaction.Damage:0.##} 피해"
        };

        private static string Name(string[] names, int index) => index >= 0 && index < names.Length ? names[index] : "?";

        /// <summary>원소 탭: 원소마다 계열·역할·전투 수치·고유 효과를 한 줄씩 보여 준다.</summary>
        internal static void BuildElements(ObservatoryUi ui, RectTransform parent, GameRules rules, string[] names,
            float width, float height, Palette palette)
        {
            float[] columns = { 0, 150, 220, 290, 352, 414, 476, 542, 604, 666 };
            string[] headers = { "원소", "계열", "역할", "체력", "공격", "공속", "사거리", "방어", "관통", "고유 효과" };
            int count = Mathf.Min(names.Length, rules.Elements.Count);
            float rowHeight = Mathf.Min(40, (height - 34) / Mathf.Max(1, count));
            for (int column = 0; column < headers.Length; column++)
            {
                float columnWidth = (column + 1 < columns.Length ? columns[column + 1] : width) - columns[column];
                ui.Label(parent, "Codex header", headers[column], 15, columns[column] + 6, 0, columnWidth - 6, 30, palette.Gold);
            }
            for (int index = 0; index < count; index++)
            {
                ElementDefinition element = rules.Elements[index];
                float y = 32 + index * rowHeight;
                if (index % 2 == 0) ObservatoryUi.Panel(parent, "Codex row", 0, y, width, rowHeight - 1, palette.Stripe);
                ui.Icon(parent, "Codex icon", ui.Art.Element(element.Id), 6, y + (rowHeight - 24) * .5f, 24, 24);
                ui.Label(parent, "Codex name", names[index], 15, 36, y, columns[1] - 36, rowHeight, palette.Text);
                string[] values =
                {
                    GroupName(element.Group), RoleName(element.Role), $"{element.Hp:0.##}", $"{element.Attack:0.##}",
                    $"{element.AttacksPerSecond:0.##}", $"{element.Range:0.##}", $"{element.Armor:0.##}", $"{element.Penetration:0.##}"
                };
                for (int column = 0; column < values.Length; column++)
                    ui.Label(parent, "Codex value", values[column], 15, columns[column + 1] + 6, y,
                        columns[column + 2] - columns[column + 1] - 6, rowHeight, palette.Text);
                TMP_Text effect = ui.Label(parent, "Codex effect", ElementTooltip.DescribeEffect(element), 13,
                    columns[9] + 6, y, width - columns[9] - 10, rowHeight, palette.Muted);
                effect.enableAutoSizing = true;
                effect.fontSizeMin = 10;
                effect.fontSizeMax = 13;
                effect.textWrappingMode = TextWrappingModes.Normal;
            }
            ui.Label(parent, "Codex footnote", "방어는 받는 피해를 깎고 관통은 그 방어를 무시합니다. 대장은 체력 ×" +
                rules.CaptainHealthMultiplier.ToString("0.##") + ".", 13, 6, 34 + count * rowHeight, width - 12, 24, palette.Muted);
        }

        /// <summary>시너지 탭: 시너지마다 조합·발동 조건·효과를 보여 준다. 튜토리얼 패널도 이 탭만 쓴다.</summary>
        internal static void BuildSynergies(ObservatoryUi ui, RectTransform parent, GameRules rules, string[] names,
            float width, float height, Palette palette, bool compact = false)
        {
            int count = rules.Reactions.Count;
            if (compact)
            {
                float line = Mathf.Min(64, height / Mathf.Max(1, count));
                for (int index = 0; index < count; index++)
                {
                    ReactionDefinition reaction = rules.Reactions[index];
                    TMP_Text entry = ui.Label(parent, "Synergy entry",
                        $"<b>{reaction.DisplayName}</b>  {Combination(reaction, names)}\n" +
                        $"<size=85%>{Condition(reaction, names)} → {Effect(reaction)}</size>",
                        14, 0, index * line, width, line, palette.Text);
                    entry.richText = true;
                    entry.enableAutoSizing = true;
                    entry.fontSizeMin = 10;
                    entry.fontSizeMax = 14;
                    entry.textWrappingMode = TextWrappingModes.Normal;
                }
                return;
            }
            float[] columns = { 0, 140, 330, 680 };
            string[] headers = { "시너지", "조합", "발동 조건", "효과" };
            for (int column = 0; column < headers.Length; column++)
            {
                float columnWidth = (column + 1 < columns.Length ? columns[column + 1] : width) - columns[column];
                ui.Label(parent, "Synergy header", headers[column], 15, columns[column] + 6, 0, columnWidth - 6, 30, palette.Gold);
            }
            float rowHeight = Mathf.Min(48, (height - 34) / Mathf.Max(1, count));
            for (int index = 0; index < count; index++)
            {
                ReactionDefinition reaction = rules.Reactions[index];
                float y = 32 + index * rowHeight;
                if (index % 2 == 0) ObservatoryUi.Panel(parent, "Synergy row", 0, y, width, rowHeight - 1, palette.Stripe);
                string[] values = { reaction.DisplayName, Combination(reaction, names), Condition(reaction, names), Effect(reaction) };
                for (int column = 0; column < values.Length; column++)
                {
                    float columnWidth = (column + 1 < columns.Length ? columns[column + 1] : width) - columns[column];
                    TMP_Text cell = ui.Label(parent, "Synergy value", values[column], 15, columns[column] + 6, y,
                        columnWidth - 10, rowHeight, column == 0 ? palette.Accent : palette.Text);
                    cell.enableAutoSizing = true;
                    cell.fontSizeMin = 11;
                    cell.fontSizeMax = 15;
                    cell.textWrappingMode = TextWrappingModes.Normal;
                }
            }
            ui.Label(parent, "Synergy footnote", "조합 원소가 같은 분대에 함께 있어야 발동합니다.", 13, 6,
                34 + count * rowHeight, width - 12, 24, palette.Muted);
        }
    }
}
