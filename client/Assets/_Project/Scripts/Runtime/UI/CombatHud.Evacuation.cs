using System;
using System.Collections.Generic;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    public sealed partial class CombatHud
    {
        private WorldMapLayout battlefieldLayout;
        private RectTransform evacuationPanel;
        private TMP_Text evacuationStatus;
        private TMP_Dropdown evacuationSites;
        private Button evacuationStart;
        private readonly List<int> evacuationSiteIds = new List<int>();
        private ulong evacuationKnownSites;
        private bool evacuationUsed, evacuationObserved;
        private double evacuationNoticeUntil;
        private string evacuationNotice, evacuationPending;
        internal event Action<int> EvacuationRequested;

        private void BuildEvacuationControls(ObservatoryUi ui)
        {
            evacuationPanel = ObservatoryUi.Panel(content.transform, "Evacuation", 0, 0, 290, 110, ObservatoryUi.Surface, true);
            if (useElementalHudFrame)
            {
                // 본진 체력과 오른쪽 관리 창을 가리지 않도록 전장 안내 아래에 배치한다.
                float top = Mathf.Max(150, Mathf.Max(guidanceTop, tacticalMargin + tacticalEmblemSize.y + 38));
                float y = top + guidanceHeight + guidanceFontSize * 2 + 8;
                ObservatoryUi.Place(evacuationPanel, new Vector2(.5f, 1), new Vector2(0, -y), evacuationPanel.sizeDelta);
            }
            else ObservatoryUi.Place(evacuationPanel, Vector2.one, new Vector2(-15, -108), evacuationPanel.sizeDelta);
            evacuationStatus = ui.Label(evacuationPanel, "Evacuation status", "", 14, 11, 6, 268, 42, ObservatoryUi.TextColor);
            evacuationSites = ui.Dropdown(evacuationPanel, Array.Empty<string>(), 0, 11, 52, 160);
            evacuationSites.captionText.rectTransform.offsetMax = new Vector2(-33, -7);
            foreach (TMP_Text label in new[] { evacuationSites.captionText, evacuationSites.itemText })
            {
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.enableAutoSizing = true;
                label.fontSizeMin = 11;
                label.fontSizeMax = 15;
            }
            evacuationStart = ui.Button(evacuationPanel, "양자 철수", 179, 52, 100, 42, () =>
            {
                int index = evacuationSites.value;
                if ((uint)index < (uint)evacuationSiteIds.Count)
                    EvacuationRequested?.Invoke(evacuationSiteIds[index]);
            });
            evacuationPanel.gameObject.SetActive(false);
        }

        internal void SetBattlefieldLayout(WorldMapLayout layout)
        {
            if (battlefieldLayout != layout) ResetEvacuation();
            battlefieldLayout = layout;
            Map?.SetPublicLayout(layout);
        }

        internal void MarkEvacuationPending(string message)
        {
            evacuationPending = message;
            if (evacuationStart != null) evacuationStart.interactable = false;
            if (evacuationStatus != null) evacuationStatus.text = message;
        }

        internal void ShowEvacuationResult(string message)
        {
            evacuationPending = null;
            evacuationNotice = message;
            evacuationNoticeUntil = Time.unscaledTimeAsDouble + defenseAlertSeconds;
        }

        internal bool ObserveEvacuation(GameplayFrame frame)
        {
            EvacuationView state = frame.Evacuation;
            bool moved = evacuationObserved && state.Used && !evacuationUsed;
            evacuationObserved = true;
            evacuationUsed = state.Used;
            if (moved) ShowEvacuationResult("양자 철수 완료 · 원시핵 이전");
            if (evacuationPanel == null || battlefieldLayout == null) return moved;
            if (evacuationKnownSites != state.ScoutedSites)
            {
                evacuationKnownSites = state.ScoutedSites;
                evacuationSiteIds.Clear();
                var labels = new List<string>();
                foreach (var site in battlefieldLayout.RetreatSites)
                {
                    if ((state.ScoutedSites & (1UL << (site.Id - 1))) == 0) continue;
                    evacuationSiteIds.Add(site.Id);
                    labels.Add($"후방 {site.Id} · {site.Position.X:0}, {site.Position.Y:0}");
                }
                evacuationSites.ClearOptions();
                evacuationSites.AddOptions(labels);
            }
            bool casting = state.EndTick > frame.Tick;
            bool warning = state.WarningEndTick > frame.Tick;
            bool siege = warning || state.SiegeEndTick > frame.Tick;
            bool notice = Time.unscaledTimeAsDouble < evacuationNoticeUntil;
            bool choose = siege && !state.Used && !casting && evacuationSiteIds.Count > 0;
            evacuationPanel.gameObject.SetActive(siege || casting || notice || evacuationPending != null);
            evacuationSites.gameObject.SetActive(choose);
            evacuationStart.gameObject.SetActive(choose);
            evacuationStart.interactable = evacuationPending == null && frame.RecallSquad == 0;
            string text = casting ? $"양자 철수 중 · {(state.EndTick - frame.Tick) * rules.DeltaTime:0.0}초" :
                notice ? evacuationNotice :
                evacuationPending ?? (warning ? $"원시핵 공성 예고 · {(state.WarningEndTick - frame.Tick) * rules.DeltaTime:0.0}초" : "원시핵 공성 중");
            if (siege && !casting && !notice && evacuationPending == null)
            {
                if (state.Used) text += " · 철수 사용함";
                else if (evacuationSiteIds.Count == 0) text += "\n후방 정찰 필요";
                else if (frame.RecallSquad != 0) text += "\n분대 귀환 시전 중";
            }
            if (evacuationStatus.text != text) evacuationStatus.text = text;
            return moved;
        }

        internal void ResetEvacuation()
        {
            evacuationUsed = evacuationObserved = false;
            evacuationKnownSites = 0;
            evacuationNoticeUntil = 0;
            evacuationNotice = evacuationPending = null;
            evacuationSiteIds.Clear();
            if (evacuationSites != null) evacuationSites.ClearOptions();
            if (evacuationPanel != null) evacuationPanel.gameObject.SetActive(false);
        }
    }
}
