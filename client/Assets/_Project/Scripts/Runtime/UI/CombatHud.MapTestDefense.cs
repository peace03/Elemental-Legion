using System.Collections.Generic;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;

namespace ElementalLegion.Client.UI
{
    public sealed partial class CombatHud
    {
        private TMP_Text tacticalAttackedBuildingName;
        private RectTransform tacticalAttackedBuildingRow, tacticalAttackedBuildingFill;
        private Dictionary<int, (BuildingKind Kind, float Health)> previousDefenseHealth = new();
        private Dictionary<int, (BuildingKind Kind, float Health)> currentDefenseHealth = new();
        private int tacticalDefenseOwner, tacticalAttackedBuildingId;
        private long tacticalDefenseTick = -1;
        private double tacticalAttackedBuildingUntil;

        private void BuildTacticalDefenseRow(ObservatoryUi ui)
        {
            tacticalAttackedBuildingRow = ObservatoryUi.Panel(basePanel, "Attacked building", 37, 66, 176, 27,
                new Color32(33, 25, 23, 236));
            tacticalAttackedBuildingName = ui.Label(tacticalAttackedBuildingRow, "Attacked building name", "", 13,
                8, 1, 160, 19, ObservatoryUi.Danger);
            tacticalAttackedBuildingName.textWrappingMode = TextWrappingModes.NoWrap;
            RectTransform track = ObservatoryUi.Panel(tacticalAttackedBuildingRow, "Attacked building health track",
                8, 21, 160, 3, ObservatoryUi.Raised);
            tacticalAttackedBuildingFill = ObservatoryUi.Panel(track, "Attacked building health fill",
                0, 0, 0, 0, ObservatoryUi.Danger);
            ObservatoryUi.Fill(tacticalAttackedBuildingFill);
            tacticalAttackedBuildingFill.anchorMax = Vector2.up;
            ResetTacticalDefenseRow();
        }

        private void RefreshTacticalDefenseRow(GameplayFrame frame, double now)
        {
            if (tacticalAttackedBuildingRow == null) return;
            if (frame == null || frame.PlayerId <= 0 || frame.Tick < 0)
            {
                ResetTacticalDefenseRow();
                return;
            }
            if (tacticalDefenseOwner != frame.PlayerId) ResetTacticalDefenseRow();
            if (frame.Tick <= tacticalDefenseTick) return;
            tacticalDefenseOwner = frame.PlayerId;
            tacticalDefenseTick = frame.Tick;

            if (!frame.SpatialReady)
            {
                previousDefenseHealth.Clear();
                HideTacticalAttackedBuilding();
                return;
            }
            TickTacticalDefenseRow(now);

            BuildingView latestTarget = default;
            BuildingView damagedBuilding = default;
            float largestDamage = 0;
            currentDefenseHealth.Clear();
            foreach (BuildingView building in frame.Buildings)
            {
                if (building.OwnerId != frame.PlayerId || building.Id <= 0 || building.Abandoned ||
                    building.GhostEndTick != 0 || !float.IsFinite(building.Health) || !float.IsFinite(building.MaxHealth) ||
                    building.Health <= 0 || building.Health > building.MaxHealth) continue;

                currentDefenseHealth[building.Id] = (building.Kind, building.Health);
                if (building.Id == tacticalAttackedBuildingId) latestTarget = building;

                // 원시핵 공격 이벤트에는 자기권이 흡수한 피해도 합산된다.
                if (!previousDefenseHealth.TryGetValue(building.Id, out var previous) || previous.Kind != building.Kind) continue;
                float damage = previous.Health - building.Health;
                if (damage <= largestDamage) continue;
                largestDamage = damage;
                damagedBuilding = building;
            }
            (previousDefenseHealth, currentDefenseHealth) = (currentDefenseHealth, previousDefenseHealth);

            if (damagedBuilding.Id > 0)
            {
                latestTarget = damagedBuilding;
                tacticalAttackedBuildingId = damagedBuilding.Id;
                tacticalAttackedBuildingUntil = now + Mathf.Max(1, defenseAlertSeconds);
            }
            if (latestTarget.Id <= 0)
            {
                HideTacticalAttackedBuilding();
                return;
            }
            tacticalAttackedBuildingName.text = BuildingTooltip.Name(latestTarget.Kind);
            tacticalAttackedBuildingFill.anchorMax = new Vector2(latestTarget.Health / latestTarget.MaxHealth, 1);
            SetTacticalAttackedBuildingVisible(true);
        }

        private void TickTacticalDefenseRow(double now)
        {
            if (tacticalAttackedBuildingId > 0 && now >= tacticalAttackedBuildingUntil) HideTacticalAttackedBuilding();
        }

        private void ResetTacticalDefenseRow()
        {
            tacticalDefenseTick = -1;
            tacticalDefenseOwner = 0;
            previousDefenseHealth.Clear();
            currentDefenseHealth.Clear();
            HideTacticalAttackedBuilding();
        }

        private void HideTacticalAttackedBuilding()
        {
            tacticalAttackedBuildingId = 0;
            tacticalAttackedBuildingUntil = 0;
            SetTacticalAttackedBuildingVisible(false);
        }

        private void SetTacticalAttackedBuildingVisible(bool visible)
        {
            if (tacticalAttackedBuildingRow == null || tacticalAttackedBuildingRow.gameObject.activeSelf == visible) return;
            tacticalAttackedBuildingRow.gameObject.SetActive(visible);
            InvalidateHudLayout();
        }
    }
}
