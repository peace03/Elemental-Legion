using System.Collections.Generic;
using ElementalLegion.Shared.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>시험 전장의 두 원소 고리와 방향이 있는 화살표를 그리고, 선택한 원소의 피해 배율을 표시한다.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class TacticalMatchupGraph : Graphic
    {
        private static readonly Vector2 NatureCenter = new(308, 349);
        private static readonly Vector2 EnergyCenter = new(888, 349);
        private static readonly Color CrossInk = new Color32(214, 184, 128, 255);
        private static readonly Color NodeFill = new Color32(36, 41, 42, 255);
        private static readonly Color NodeEdge = new Color32(123, 116, 96, 255);

        private readonly List<int>[] rings = { new(), new() };
        private readonly List<(int From, int To)> advantages = new(), counters = new();
        private readonly TMP_Text[] titles = new TMP_Text[3], ratios = new TMP_Text[3], relations = new TMP_Text[3];
        private readonly Vector2[] route = new Vector2[10];
        private GameRules rules;
        private string[] names;
        private Vector2[] positions;
        private Sprite[] sprites;
        private Image selectedIcon;
        private TMP_Text heading, caption;
        private Color teal, salmon;
        private int selected = -1;

        internal void Build(ObservatoryUi ui, GameRules gameRules, GameDataDocument document, string[] elementNames,
            int initialElement, Color text, Color muted, Color advantage, Color disadvantage, Color gold, Color divider)
        {
            rules = gameRules;
            names = elementNames;
            teal = advantage;
            salmon = disadvantage;
            raycastTarget = false;
            positions = new Vector2[names.Length];
            sprites = new Sprite[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                string id = rules.Elements[i].Id;
                sprites[i] = ui.Art.Element(id);
                string counter = (string)document.Root["crossCounters"][id];
                if (counter != null) counters.Add((i, rules.ElementIndex(counter)));
            }
            BuildRing(ui, document, "nature", "자연 원소", NatureCenter, rings[0], text, gold);
            BuildRing(ui, document, "energy", "에너지 원소", EnergyCenter, rings[1], text, gold);
            ObservatoryUi.Panel(transform, "Details divider", 32, 507, 1136, 1, divider);
            selectedIcon = ui.Icon(transform, "Selected icon", null, 33, 518, 33, 33);
            heading = ui.Label(transform, "Selection", "", 24, 78, 515, 180, 40, teal);
            caption = ui.Label(transform, "Selection caption", "선택한 원소", 16, 114, 518, 680, 36, muted);
            for (int i = 0; i < 3; i++)
            {
                RectTransform card = ObservatoryUi.Panel(transform, "Matchup detail", 32 + i * 384, 559, 368, 85, NodeFill);
                card.GetComponent<LegionUiFrame>().Style(6, .8f, divider);
                Color ink = i == 0 ? teal : i == 1 ? salmon : CrossInk;
                titles[i] = ui.Label(card, "Relation category", "", 17, 17, 6, 259, 34, ink);
                ratios[i] = ui.Label(card, "Ratio", "", 23, 276, 6, 75, 34, ink);
                ratios[i].alignment = TextAlignmentOptions.MidlineRight;
                relations[i] = ui.Label(card, "Relation", "", 21, 17, 42, 334, 36, text);
                relations[i].enableAutoSizing = true;
                relations[i].fontSizeMin = 13;
                relations[i].fontSizeMax = 21;
            }
            Select(initialElement >= 0 && initialElement < names.Length ? initialElement : -1);
        }

        internal void SelectInitialElement(int element)
        {
            // 첫 서버 상태보다 그래프가 먼저 열려도 기본 원소를 잡되, 사용자의 선택은 유지한다.
            if (selected < 0 && element >= 0 && element < names.Length) Select(element);
        }

        private void BuildRing(ObservatoryUi ui, GameDataDocument document, string key, string title,
            Vector2 center, List<int> ring, Color text, Color gold)
        {
            ui.Label(transform, title, title, 22, center.x - 125, 137, 250, 36, gold).alignment = TextAlignmentOptions.Center;
            foreach (var id in document.Root["rings"][key]) ring.Add(rules.ElementIndex((string)id));
            for (int i = 0; i < ring.Count; i++)
            {
                int element = ring[i];
                Vector2 point = positions[element] = Ellipse(center, i * Mathf.PI * 2 / ring.Count);
                RectTransform node = ObservatoryUi.Rect(transform, names[element], point.x - 32, point.y - 32, 64, 64);
                var hit = node.gameObject.AddComponent<Image>();
                hit.color = Color.clear;
                var button = node.gameObject.AddComponent<Button>();
                var icon = ui.Icon(node, "Element icon", sprites[element], 16, 8, 32, 32);
                button.targetGraphic = icon;
                button.onClick.AddListener(() => Select(element));
                TMP_Text label = ui.Label(node, "Element name", names[element], 16, 2, 35, 60, 25, text);
                label.alignment = TextAlignmentOptions.Center;
                label.enableAutoSizing = true;
                label.fontSizeMin = 12;
                label.fontSizeMax = 16;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                foreach (int other in ring)
                    if (rules.Matchup(element, other) > 1) advantages.Add((element, other));
            }
        }

        private void Select(int element)
        {
            selected = element;
            selectedIcon.enabled = element >= 0;
            heading.text = element >= 0 ? names[element] : "";
            caption.text = element >= 0 ? "선택한 원소" : "원소를 선택하면 공격 방향과 피해 배율이 표시됩니다.";
            caption.rectTransform.anchoredPosition = new Vector2(element >= 0 ? 78 + heading.preferredWidth + 14 : 32, -518);
            titles[0].text = element >= 0 ? names[element] + AttackParticle(names[element]) + " 공격할 때 유리" : "공격 유리";
            titles[1].text = element >= 0 ? names[element] + AttackParticle(names[element]) + " 공격할 때 불리" : "공격 불리";
            titles[2].text = "교차 상성";
            for (int i = 0; i < ratios.Length; i++)
                ratios[i].text = relations[i].text = "";
            if (element >= 0)
            {
                selectedIcon.sprite = sprites[element];
                var wins = new List<string>();
                var losses = new List<string>();
                var ring = rings[rules.Elements[element].Group == ElementGroup.Nature ? 0 : 1];
                int origin = ring.IndexOf(element);
                for (int step = 1; step < ring.Count; step++)
                {
                    int other = ring[(origin + step) % ring.Count];
                    float ratio = rules.Matchup(element, other);
                    if (ratio == 1) continue;
                    int category = ratio > 1 ? 0 : 1;
                    ratios[category].text = ClientScreen.DamageRatio(ratio);
                    (category == 0 ? wins : losses).Add(names[other]);
                }
                if (wins.Count > 0) relations[0].text = names[element] + " → " + string.Join(" · ", wins);
                if (losses.Count > 0) relations[1].text = names[element] + " → " + string.Join(" · ", losses);
                var cross = new List<string>();
                foreach (var edge in counters)
                {
                    if (edge.From != element && edge.To != element) continue;
                    ratios[2].text = ClientScreen.DamageRatio(rules.Matchup(edge.From, edge.To));
                    cross.Add(names[edge.From] + " → " + names[edge.To]);
                }
                relations[2].text = string.Join("  /  ", cross);
            }
            SetVerticesDirty();
        }

        private static string AttackParticle(string name)
        {
            // 받침이 없거나 ㄹ 받침이면 ‘로’, 나머지 받침에는 ‘으로’를 쓴다.
            int last = name[name.Length - 1] - '가';
            int final = last >= 0 && last <= '힣' - '가' ? last % 28 : 0;
            return final == 0 || final == 8 ? "로" : "으로";
        }

        private static Vector2 Ellipse(Vector2 center, float angle)
            => center + new Vector2(177 * Mathf.Sin(angle), -126 * Mathf.Cos(angle));

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (positions == null) return;
            RingOutline(mesh, NatureCenter);
            RingOutline(mesh, EnergyCenter);
            foreach (var edge in advantages)
                if (edge.From != selected && edge.To != selected)
                    DrawStraightArrow(mesh, positions[edge.From], positions[edge.To], new Color32(51, 58, 57, 255), .7f, 4);
            foreach (var edge in advantages)
                if (edge.From == selected || edge.To == selected)
                    DrawStraightArrow(mesh, positions[edge.From], positions[edge.To], edge.From == selected ? teal : salmon, 1.65f, 9);
            foreach (var edge in counters)
                if (edge.From == selected || edge.To == selected)
                    DrawCross(mesh, positions[edge.From], positions[edge.To]);
            for (int i = 0; i < positions.Length; i++)
            {
                bool paired = false;
                foreach (var edge in counters)
                    if ((edge.From == selected && edge.To == i) || (edge.To == selected && edge.From == i)) { paired = true; break; }
                bool active = i == selected;
                if (active)
                {
                    Disc(mesh, positions[i], 35.5f, new Color32(98, 152, 143, 255));
                    Disc(mesh, positions[i], 34.6f, new Color32(26, 30, 31, 255));
                }
                Disc(mesh, positions[i], 32, active ? teal : paired ? CrossInk : NodeEdge);
                Disc(mesh, positions[i], active || paired ? 30.5f : 31.2f,
                    active ? new Color32(33, 55, 56, 255) : paired ? new Color32(56, 52, 43, 255) : NodeFill);
            }
        }

        private static void RingOutline(VertexHelper mesh, Vector2 center)
        {
            Vector2 previous = Ellipse(center, 0);
            for (int i = 1; i <= 96; i++)
            {
                Vector2 next = Ellipse(center, i * Mathf.PI * 2 / 96);
                Line(mesh, previous, next, .7f, new Color32(73, 75, 67, 255));
                previous = next;
            }
        }

        private static void DrawStraightArrow(VertexHelper mesh, Vector2 from, Vector2 to, Color tint, float width, float tip)
        {
            Vector2 direction = (to - from).normalized;
            Vector2 end = to - direction * 37;
            Line(mesh, from + direction * 36, end, width, tint);
            Arrowhead(mesh, end, direction, tip, tint);
        }

        private void DrawCross(VertexHelper mesh, Vector2 from, Vector2 to)
        {
            // 각 고리의 바깥 통로를 따라가서 일반 화살표 및 노드 이름과 겹치지 않게 한다.
            int count = 0;
            AddRouteEnd(from, EnergyCenter, ref count);
            int split = count;
            AddRouteEnd(to, NatureCenter, ref count);
            System.Array.Reverse(route, split, count - split);
            float phase = 0;
            for (int i = 1; i < count; i++)
            {
                Vector2 start = route[i - 1], vector = route[i] - start;
                float length = vector.magnitude;
                Vector2 direction = vector.normalized;
                for (float offset = 0; offset < length;)
                {
                    bool visible = phase < 7;
                    float span = Mathf.Min((visible ? 7 : 11) - phase, length - offset);
                    if (visible) Line(mesh, start + direction * offset, start + direction * (offset + span), 1.4f, CrossInk);
                    offset += span;
                    phase += span;
                    if (phase >= 11) phase = 0;
                }
            }
            Arrowhead(mesh, route[count - 1], (route[count - 1] - route[count - 2]).normalized, 9, CrossInk);
        }

        private void AddRouteEnd(Vector2 node, Vector2 center, ref int count)
        {
            const float upperLane = 186;
            if (Mathf.Abs(node.x - center.x) < 1)
            {
                // 맨 위 노드에는 반대 고리 쪽 대각선에서 접근한다.
                float sign = center == NatureCenter ? 1 : -1;
                route[count++] = node + new Vector2(26 * sign, -26);
                route[count++] = new Vector2(node.x + sign * 51, upperLane);
                return;
            }
            float side = Mathf.Sign(node.x - center.x), lane = center.x + side * 244;
            route[count++] = node + Vector2.right * (side * 36);
            route[count++] = new Vector2(lane - side * 13, node.y);
            route[count++] = new Vector2(lane, node.y - 13);
            route[count++] = new Vector2(lane, upperLane + 13);
            float towardOther = center == NatureCenter ? 1 : -1;
            route[count++] = new Vector2(lane + towardOther * 13, upperLane);
        }

        private static void Arrowhead(VertexHelper mesh, Vector2 point, Vector2 direction, float size, Color ink)
        {
            Vector2 back = point - direction * size, wing = Vector2.Perpendicular(direction) * size * .52f;
            int first = mesh.currentVertCount;
            Vertex(mesh, point, ink);
            Vertex(mesh, back + wing, ink);
            Vertex(mesh, back - wing, ink);
            mesh.AddTriangle(first, first + 1, first + 2);
        }

        private static void Line(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color ink)
        {
            Vector2 wing = Vector2.Perpendicular(b - a).normalized * (.5f * width);
            int first = mesh.currentVertCount;
            Vertex(mesh, a + wing, ink);
            Vertex(mesh, a - wing, ink);
            Vertex(mesh, b - wing, ink);
            Vertex(mesh, b + wing, ink);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
        }

        private static void Disc(VertexHelper mesh, Vector2 center, float radius, Color ink)
        {
            const int sides = 48;
            int first = mesh.currentVertCount;
            Vertex(mesh, center, ink);
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2 / sides;
                Vertex(mesh, center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, ink);
                mesh.AddTriangle(first, first + i + 1, first + (i + 1) % sides + 1);
            }
        }

        private static void Vertex(VertexHelper mesh, Vector2 point, Color ink)
            => mesh.AddVert(new Vector3(point.x, -point.y), ink, Vector2.zero);
    }
}
