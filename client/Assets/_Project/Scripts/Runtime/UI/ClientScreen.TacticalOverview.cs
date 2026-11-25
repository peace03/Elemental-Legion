using System;
using System.Collections.Generic;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    internal sealed partial class ClientScreen
    {
        private static readonly Color OverviewCard = new Color32(34, 35, 31, 255);
        private static readonly Color OverviewActiveCard = new Color32(31, 57, 54, 255);
        private static readonly Color OverviewActiveBorder = new Color32(102, 140, 131, 255);
        private const int TacticalRankStride = 77;

        private TMP_Text overviewBalance, overviewLevel, overviewPopulation;
        private readonly TMP_Text[] combatAmounts = new TMP_Text[3];
        private readonly LegionUiFrame[] squadCards = new LegionUiFrame[4];
        private Image mainElementIcon;
        private Image[] rosterIcons;
        private int[] rosterAmounts;
        private int displayedMainElement = -1;
        private int lastSquadSelection = -1;
        private long lastBalance = -1;
        private (long wins, long trained, long converted) lastCombat = (-1, -1, -1);

        private static readonly string[] JourneyLabels = { "전향", "구출", "손실", "핵 유입", "핵 소비", "시설 파괴", "공성 승리" };
        private static readonly string[] JourneyUnits = { "기", "기", "기", "핵", "핵", "개", "회" };
        private readonly TMP_Text[] journeyAmounts = new TMP_Text[7], journeyChanges = new TMP_Text[7];
        private TMP_Text journeyHint;
        private ScrollRect tacticalStandings;
        private readonly long[] lastJourneyTotal = new long[7], lastJourneyDelta = new long[7];
        private readonly List<TacticalStandingRow> tacticalRankRows = new List<TacticalStandingRow>();

        private sealed class TacticalStandingRow
        {
            internal LegionUiFrame Card;
            internal TMP_Text Rank, Name, Score;
            internal Image ColorMark;
            internal RectTransform SelfBadge;
            internal bool? IsSelf;
            internal long LastScore = -1;
        }

        private void BuildTacticalOverview(Action back, Action<Vector2> showMatchups, string heldKey)
        {
            overview = TacticalWindow("Player dashboard", 850);
            ui.Label(overview, "Heading", "현황", 42, 40, 15, 400, 64, TacticalText);
            if (heldKey != null)
            {
                float keyWidth = Mathf.Clamp(heldKey.Length * 13 + 12, 44, 186);
                RectTransform key = OverviewBox(overview, "Hold key", 991 - keyWidth, 32, keyWidth, 28, OverviewCard).rectTransform;
                FitOverviewLabel(ui.Label(key, "Binding", heldKey, 16, 3, 0, keyWidth - 6, 28, TacticalGold), TextAlignmentOptions.Center);
                ui.Label(overview, "Hold hint", "키를 떼면 닫힙니다.", 18, 996, 26, 166, 40, TacticalText)
                    .alignment = TextAlignmentOptions.MidlineRight;
            }
            else if (back != null) first = TacticalButton(overview, "돌아가기", 1007, 23, 161, 38, back);
            ObservatoryUi.Panel(overview, "Header divider", 38, 94, 553, 1.6f, TacticalRule);
            OverviewDiamond(overview, 600, 94, 5, TacticalGold);
            ObservatoryUi.Panel(overview, "Header divider right", 609, 94, 553, 1.6f, TacticalRule);
            var ownTab = TacticalButton(overview, "내 군단", 38, 118, 172, 50, null);
            var journeyTab = TacticalButton(overview, "여정 기록", 219, 118, 172, 50, null);
            if (showMatchups != null)
            {
                var entry = ui.PointerButton(overview, "원소 상성표", 964, 118, 198, 50, showMatchups);
                entry.GetComponentInChildren<TMP_Text>().fontSize = 19;
                StyleTacticalButton(entry, false);
                matchupEntry = entry;
            }
            if (first == null) first = ownTab;
            RectTransform own = ObservatoryUi.Rect(overview, "Own player", 0, 0, 737, 850);
            journeyPanel = ObservatoryUi.Rect(overview, "Journey panel", 0, 40, 737, 810);
            BuildTacticalOwn(own);
            BuildTacticalJourney();
            void SelectTab(bool journey)
            {
                own.gameObject.SetActive(!journey);
                journeyPanel.gameObject.SetActive(journey);
                StyleTacticalButton(ownTab, !journey);
                StyleTacticalButton(journeyTab, journey);
            }
            ownTab.onClick.AddListener(() => SelectTab(false));
            journeyTab.onClick.AddListener(() => SelectTab(true));
            SelectTab(false);
            ObservatoryUi.Panel(overview, "Column divider", 745, 194, 1, 610, TacticalRule);
            BuildTacticalStandings();
        }

        private static LegionUiFrame OverviewBox(RectTransform parent, string name, float x, float y, float w, float h, Color color)
        {
            var box = ObservatoryUi.Panel(parent, name, x, y, w, h, color).GetComponent<LegionUiFrame>();
            box.Style(5, 1, TacticalRule);
            return box;
        }

        private static Image OverviewDiamond(RectTransform parent, float x, float y, float size, Color color)
        {
            var rect = ObservatoryUi.Panel(parent, "Diamond", x, y, size, size, color);
            rect.pivot = Vector2.one * .5f;
            rect.localRotation = Quaternion.Euler(0, 0, 45);
            return rect.GetComponent<Image>();
        }

        private static TMP_Text FitOverviewLabel(TMP_Text label, TextAlignmentOptions alignment)
        {
            label.alignment = alignment;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMax = label.fontSize;
            label.fontSizeMin = Mathf.Min(12, label.fontSize);
            return label;
        }

        private void BuildTacticalOwn(RectTransform own)
        {
            RectTransform strip = OverviewBox(own, "Economy", 38, 194, 680, 75, OverviewCard).rectTransform;
            mainElementIcon = ui.Icon(strip, "Main element icon", null, 22, 9, 56, 56);
            mainElementIcon.enabled = false;
            overviewBalance = Metric("Core balance", TacticalGlyph.Core, 109, 178);
            overviewLevel = Metric("Base level", TacticalGlyph.Base, 287, 195);
            overviewPopulation = Metric("Population", TacticalGlyph.Population, 482, 198);

            ui.Label(own, "Squad heading", "분대 현황", 28, 39, 286, 270, 58, TacticalGold);
            for (int i = 0; i < squadCards.Length; i++)
            {
                var card = squadCards[i] = OverviewBox(own, "Squad", 38 + i * 173, 348, 161, 84, OverviewCard);
                var root = card.rectTransform;
                ui.Label(root, "Name", TacticalUiGlyph.Roman(i + 1), 31, 17, 0, 59, 84, TacticalGold);
                bool garrison = i == squadCards.Length - 1;
                if (garrison) TacticalUiGlyph.Add(root, "Garrison shield", TacticalGlyph.Guard, 54, 26, 29, 32, TacticalGold);
                float left = garrison ? 84 : 68;
                dashboardSquads[i] = FitOverviewLabel(ui.Label(root, "Count", "…", 28, left, 0, 148 - left, 84, TacticalText), TextAlignmentOptions.MidlineRight);
            }

            ui.Label(own, "Roster heading", "원소 구성", 28, 39, 453, 270, 52, TacticalGold);
            TacticalUiGlyph.Add(own, "Composition population", TacticalGlyph.Population, 601, 462, 41, 33, TacticalGold);
            dashboardRosterTotal = FitOverviewLabel(ui.Label(own, "Composition total", "…", 25, 647, 453, 71, 52, TacticalText), TextAlignmentOptions.MidlineRight);
            ObservatoryUi.Panel(own, "Roster divider", 38, 505, 680, 1, TacticalRule);
            dashboardRoster = ObservatoryUi.Rect(own, "Element composition", 38, 512, 680, 206);
            ObservatoryUi.Panel(own, "Combat divider", 38, 729, 680, 1, TacticalRule);
            ui.Label(own, "Session title", "전투 기록", 28, 39, 732, 270, 48, TacticalGold);
            TacticalGlyph[] symbols = { TacticalGlyph.Victory, TacticalGlyph.Grow, TacticalGlyph.Convert };
            string[] titles = { "Battle wins", "Trained units", "Converted units" };
            for (int i = 0; i < symbols.Length; i++)
            {
                int x = 38 + 227 * i;
                if (i > 0) ObservatoryUi.Panel(own, "Combat divider", x, 788, 1, 37, TacticalRule);
                TacticalUiGlyph.Add(own, titles[i] + " icon", symbols[i], x + 42, 780, 48, 46, TacticalGold);
                combatAmounts[i] = FitOverviewLabel(ui.Label(own, titles[i], "…", 26, x + 108, 776, 112, 57, TacticalText), TextAlignmentOptions.MidlineLeft);
            }

            TMP_Text Metric(string title, TacticalGlyph glyph, float x, float width)
            {
                ObservatoryUi.Panel(strip, "Metric divider", x, 17, 1, 41, TacticalRule);
                TacticalUiGlyph.Add(strip, title + " icon", glyph, x + 20, 17, 43, 41, TacticalGold);
                return FitOverviewLabel(ui.Label(strip, title, "…", 27, x + 72, 0, width - 80, 75, TacticalText), TextAlignmentOptions.MidlineLeft);
            }
        }

        private void ObserveTacticalOverview(GameplayFrame frame, GameRules rules, string[] names, byte selectedSquads)
        {
            if (displayedMainElement != frame.MainElement)
            {
                displayedMainElement = frame.MainElement;
                mainElementIcon.sprite = ui.Art.Element(rules.Elements[displayedMainElement].Id);
                mainElementIcon.enabled = true;
            }
            if (lastBalance != frame.CoreBalance)
            {
                lastBalance = frame.CoreBalance;
                overviewBalance.text = lastBalance.ToString("N0");
            }
            overviewLevel.SetText("Lv. {0}", frame.BaseLevel);
            overviewPopulation.SetText("{0} / {1}", (float)frame.Population, frame.PopulationCap);
            foreach (var squad in frame.Squads)
            {
                int i = squad.Id - 1;
                if (i < 0 || i >= squadCards.Length) continue;
                dashboardSquads[i].SetText("{0}기", squad.MemberCount);
                if (lastSquadSelection == selectedSquads) continue;
                bool selected = (selectedSquads & (1 << i)) != 0;
                squadCards[i].color = selected ? OverviewActiveCard : OverviewCard;
                squadCards[i].Style(7, 1.3f, selected ? OverviewActiveBorder : TacticalRule);
                dashboardSquads[i].color = selected ? TacticalTeal : TacticalText;
            }
            lastSquadSelection = selectedSquads;
            if (lastCombat != (frame.BattleWins, frame.TrainedCount, frame.ConvertedCount))
            {
                lastCombat = (frame.BattleWins, frame.TrainedCount, frame.ConvertedCount);
                combatAmounts[0].text = frame.BattleWins.ToString("N0") + "회";
                combatAmounts[1].text = frame.TrainedCount.ToString("N0") + "기";
                combatAmounts[2].text = frame.ConvertedCount.ToString("N0") + "기";
            }
            UpdateTacticalRoster(frame, rules, names);
            UpdateTacticalJourney(frame.Journey);
            UpdateTacticalStandings(frame);
        }

        private void UpdateTacticalRoster(GameplayFrame frame, GameRules rules, string[] names)
        {
            if (rosterIcons == null)
            {
                int count = rules.Elements.Count;
                rosterIcons = new Image[count];
                dashboardElements = new TMP_Text[count];
                rosterAmounts = new int[count];
                int columns = (count + 1) / 2;
                float width = 680f / columns;
                for (int i = 0; i < count; i++)
                {
                    float x = (i % columns) * width, y = (i / columns) * 94;
                    rosterIcons[i] = ui.Icon(dashboardRoster, names[i], ui.Art.Element(rules.Elements[i].Id), x + (width - 51) / 2, y + 2, 51, 51);
                    dashboardElements[i] = FitOverviewLabel(ui.Label(dashboardRoster, "Composition count", "", 25, x, y + 49, width, 39, TacticalText), TextAlignmentOptions.Center);
                    rosterAmounts[i] = -1;
                }
            }
            dashboardRosterTotal.SetText("{0}기", frame.Population);
            for (int i = 0; i < rosterIcons.Length; i++)
            {
                int amount = frame.ElementCounts[i];
                if (rosterAmounts[i] == amount) continue;
                rosterAmounts[i] = amount;
                rosterIcons[i].color = amount > 0 ? Color.white : new Color(.9f, .9f, .9f, 1);
                dashboardElements[i].SetText("{0}", amount);
            }
        }

        private void BuildTacticalJourney()
        {
            ui.Label(journeyPanel, "Metric heading", "기록 항목", 17, 44, 157, 200, 38, TacticalMuted);
            ui.Label(journeyPanel, "Journey total heading", "여정 누적", 23, 248, 155, 206, 42, TacticalGold).alignment = TextAlignmentOptions.MidlineRight;
            ui.Label(journeyPanel, "Journey since last heading", "마지막 확인 이후", 21, 471, 155, 226, 42, TacticalGold).alignment = TextAlignmentOptions.MidlineRight;
            ObservatoryUi.Panel(journeyPanel, "Table heading rule", 32, 205, 680, 1, TacticalGold);
            for (int i = 0; i < JourneyLabels.Length; i++)
            {
                int top = 212 + i * 55;
                if ((i & 1) == 0)
                {
                    var stripe = ObservatoryUi.Panel(journeyPanel, "Row stripe", 32, top, 680, 52, OverviewCard);
                    stripe.GetComponent<LegionUiFrame>().Style(0, 0, Color.clear);
                }
                ui.Label(journeyPanel, "Metric", JourneyLabels[i], 21, 47, top, 180, 52, TacticalText);
                journeyAmounts[i] = FitOverviewLabel(ui.Label(journeyPanel, "Total", "…", 23, 231, top, 222, 52, TacticalText), TextAlignmentOptions.MidlineRight);
                journeyChanges[i] = FitOverviewLabel(ui.Label(journeyPanel, "Delta", "…", 21, 464, top, 232, 52, TacticalMuted), TextAlignmentOptions.MidlineRight);
                lastJourneyTotal[i] = lastJourneyDelta[i] = -1;
            }
            ObservatoryUi.Panel(journeyPanel, "Table bottom rule", 32, 603, 680, 1, TacticalRule);
            journeyHint = ui.Label(journeyPanel, "Journey confirmation hint", "서버 결과 수신 중…", 17, 44, 613, 665, 40, TacticalMuted);
        }

        private void UpdateTacticalJourney(JourneyResultView journey)
        {
            bool ready = journey.Id > 0;
            journeyHint.text = ready ? "현황판을 닫으면 확인 기준을 갱신합니다." : "서버 결과 수신 중…";
            JourneyTotals total = journey.Total, delta = journey.SinceLast;
            UpdateJourneyLine(0, ready, total.Converted, delta.Converted);
            UpdateJourneyLine(1, ready, total.Rescued, delta.Rescued);
            UpdateJourneyLine(2, ready, total.Lost, delta.Lost);
            UpdateJourneyLine(3, ready, total.CoresIn, delta.CoresIn);
            UpdateJourneyLine(4, ready, total.CoresSpent, delta.CoresSpent);
            UpdateJourneyLine(5, ready, total.BuildingsDestroyed, delta.BuildingsDestroyed);
            UpdateJourneyLine(6, ready, total.SiegeWins, delta.SiegeWins);
        }

        private void UpdateJourneyLine(int i, bool ready, long total, long delta)
        {
            if (!ready) total = delta = -1;
            if (lastJourneyTotal[i] != total)
            {
                lastJourneyTotal[i] = total;
                journeyAmounts[i].text = ready ? total.ToString("N0") + JourneyUnits[i] : "…";
            }
            if (lastJourneyDelta[i] == delta) return;
            lastJourneyDelta[i] = delta;
            journeyChanges[i].text = ready ? (delta > 0 ? "+" : "") + delta.ToString("N0") + JourneyUnits[i] : "…";
            journeyChanges[i].color = delta > 0 ? TacticalTeal : TacticalMuted;
        }

        private void BuildTacticalStandings()
        {
            var board = ObservatoryUi.Rect(overview, "Connected standings", 771, 194, 390, 600);
            ui.Label(board, "Standings title", "세력 현황", 26, 1, 0, 390, 44, TacticalGold);
            ui.Label(board, "Rank heading", "순위", 16, 0, 54, 64, 44, TacticalMuted).alignment = TextAlignmentOptions.Center;
            ui.Label(board, "Player heading", "닉네임", 16, 85, 54, 180, 44, TacticalMuted);
            ui.Label(board, "Score heading", "총점", 16, 277, 54, 110, 44, TacticalMuted).alignment = TextAlignmentOptions.MidlineRight;
            ObservatoryUi.Panel(board, "Headings rule", 0, 97, 404, 1, TacticalRule);
            noStandings = ui.Label(board, "Empty standings", "서버 상태 수신 중…", 17, 16, 109, 376, 51, TacticalMuted);
            GameObject root = RuntimeUiControls.CreateScrollView();
            root.name = "Standings scroll";
            root.transform.SetParent(board, false);
            ObservatoryUi.Place((RectTransform)root.transform, Vector2.up, new Vector2(0, -109), new Vector2(404, 372));
            root.GetComponent<Image>().color = Color.clear;
            var scroll = tacticalStandings = root.GetComponent<ScrollRect>();
            scroll.horizontalScrollbar.gameObject.SetActive(false);
            scroll.horizontalScrollbar = null;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            ObservatoryUi.StyleScroll(scroll);
            scroll.verticalScrollbar.GetComponent<Image>().color = OverviewCard;
            scroll.verticalScrollbar.targetGraphic.color = TacticalMuted;
            scroll.verticalScrollbar.gameObject.SetActive(false);
            standingsContent = scroll.content;
            standingsContent.sizeDelta = Vector2.zero;
        }

        private TacticalStandingRow AddTacticalStanding(int i)
        {
            var card = OverviewBox(standingsContent, "Standing", 0, i * TacticalRankStride, 404, 64, OverviewCard);
            RectTransform root = card.rectTransform;
            root.anchorMax = Vector2.one;
            root.sizeDelta = new Vector2(0, 64);
            var rank = ui.Label(root, "Rank", (i + 1).ToString(), 24, 0, 0, 64, 64, TacticalMuted);
            rank.alignment = TextAlignmentOptions.Center;
            var mark = OverviewDiamond(root, 68, 32, 6, Color.white);
            var name = FitOverviewLabel(ui.Label(root, "Nickname", "", 22, 84, 0, 162, 64, TacticalText), TextAlignmentOptions.MidlineLeft);
            name.richText = false;
            RectTransform selfBadge = OverviewBox(root, "Self badge", 246, 19, 29, 26, OverviewActiveCard).rectTransform;
            ui.Label(selfBadge, "Badge label", "나", 14, 0, 0, 29, 26, TacticalTeal).alignment = TextAlignmentOptions.Center;
            var score = FitOverviewLabel(ui.Label(root, "Total score", "", 25, 280, 0, 106, 64, TacticalText), TextAlignmentOptions.MidlineRight);
            var row = new TacticalStandingRow { Card = card, Rank = rank, Name = name, Score = score, SelfBadge = selfBadge, ColorMark = mark };
            tacticalRankRows.Add(row);
            return row;
        }

        private void UpdateTacticalStandings(GameplayFrame frame)
        {
            int count = frame.Standings.Count;
            noStandings.gameObject.SetActive(count == 0);
            if (count == 0) noStandings.text = "현재 접속한 플레이어가 없습니다.";
            for (int i = 0; i < count; i++)
            {
                var row = i < tacticalRankRows.Count ? tacticalRankRows[i] : AddTacticalStanding(i);
                if (!row.Card.gameObject.activeSelf) row.Card.gameObject.SetActive(true);
                PlayerStanding standing = frame.Standings[i];
                bool self = standing.PlayerId == frame.PlayerId;
                if (row.IsSelf != self || row.Name.text != standing.Nickname)
                {
                    row.IsSelf = self;
                    row.Name.text = standing.Nickname;
                    row.Card.color = self ? OverviewActiveCard : OverviewCard;
                    row.Card.Style(5, 1, self ? OverviewActiveBorder : TacticalRule);
                    row.Name.color = row.Score.color = self ? TacticalTeal : TacticalText;
                    row.Rank.color = self ? TacticalTeal : i == 0 ? TacticalGold : TacticalMuted;
                    row.SelfBadge.gameObject.SetActive(self);
                    if (self)
                    {
                        float nameWidth = Mathf.Min(row.Name.preferredWidth, row.Name.rectTransform.sizeDelta.x);
                        row.SelfBadge.anchoredPosition = new Vector2(84 + nameWidth + 9, -19);
                    }
                }
                row.ColorMark.color = PlayerColors.Get(standing.ColorId);
                if (row.LastScore != standing.Score)
                {
                    row.LastScore = standing.Score;
                    row.Score.text = standing.Score.ToString("N0");
                }
            }
            for (int i = count; i < tacticalRankRows.Count; i++)
                if (tacticalRankRows[i].Card.gameObject.activeSelf) tacticalRankRows[i].Card.gameObject.SetActive(false);
            float height = count == 0 ? 0 : (count - 1) * TacticalRankStride + 64;
            if (standingsContent.sizeDelta.y != height)
            {
                standingsContent.sizeDelta = new Vector2(0, height);
                tacticalStandings.verticalScrollbar.gameObject.SetActive(height > tacticalStandings.viewport.rect.height);
            }
        }
    }
}
