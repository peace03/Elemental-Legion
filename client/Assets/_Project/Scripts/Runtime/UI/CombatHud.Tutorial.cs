using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    public sealed partial class CombatHud
    {
        /// <summary>
        /// 튜토리얼 목표에 맞는 HUD 사각형을 돌려준다. 강조할 HUD가 없거나 아직 만들지 않았으면 null이다.
        /// 게임 상태와 열린 창은 바꾸지 않는다. 전장의 원시핵은 HUD 사각형이 없어 화면 위치를 따라가는 빈 표식을 돌려준다.
        /// </summary>
        internal RectTransform TutorialTarget(TutorialObjective objective)
        {
            switch (objective)
            {
                case TutorialObjective.MinimapCamera:
                    return mapPanel;
                case TutorialObjective.BaseFocus:
                    return BaseFocusRect();
                case TutorialObjective.UpgradeBase:
                    // 원시핵 카드가 열려 있으면 업그레이드 버튼, 아니면 전장의 원시핵, 화면 밖이면 본진 보기 버튼이다.
                    RectTransform upgrade = construction?.BaseUpgradeButton;
                    if (upgrade == null) return OwnBaseMarker() ?? BaseFocusRect();
                    // 서버 응답 대기로 버튼이 잠긴 동안은 카드의 진행 문구가 안내하므로 강조하지 않는다.
                    return upgrade.GetComponent<Button>().IsInteractable() ? upgrade : null;
                case TutorialObjective.SelectFieldSquad:
                case TutorialObjective.SelectGarrison:
                case TutorialObjective.SelectAllField:
                case TutorialObjective.QuickTransfer:
                case TutorialObjective.Rally:
                    return squadPanel;
                case TutorialObjective.Dashboard:
                    return ActiveRect(dashboardButton);
                case TutorialObjective.PickupCores:
                    return tacticalCores != null ? tacticalCores.rectTransform : hudHeader;
                case TutorialObjective.BuildCollector:
                case TutorialObjective.BuildForge:
                case TutorialObjective.Demolish:
                case TutorialObjective.UpgradeFacility:
                    return ActiveRect(managementButtons[1]);
                case TutorialObjective.Train:
                case TutorialObjective.TrainEachForge:
                    return ActiveRect(managementButtons[0]);
                case TutorialObjective.Recall:
                    return ActiveRect(recall);
                case TutorialObjective.Evacuate:
                    return ActiveRect(evacuationStart);
                default:
                    return null;
            }
        }

        private RectTransform BaseFocusRect() =>
            baseFocusLabel != null ? ActiveRect(baseFocusLabel.GetComponentInParent<Button>()) : null;

        private RectTransform tutorialBaseMarker;

        /// <summary>내 원시핵의 클릭 범위를 화면에 투영한 사각형이다. 관측이 없거나 원시핵이 화면 밖이면 null이다.</summary>
        private RectTransform OwnBaseMarker()
        {
            if (observation == null || visuals == null || content == null) return null;
            UnityEngine.Camera view = visuals.TargetCamera;
            if (view == null) return null;
            foreach (BuildingView building in observation.Buildings)
            {
                if (building.Kind != BuildingKind.Base || building.OwnerId != observation.PlayerId) continue;
                Bounds bounds = visuals.VisualBuildingBounds(building);
                Vector3 center = view.WorldToScreenPoint(bounds.center);
                if (center.z <= 0 || !view.pixelRect.Contains(center)) return null;
                var parent = (RectTransform)content.transform;
                Canvas canvas = parent.GetComponentInParent<Canvas>();
                UnityEngine.Camera canvasCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                    ? canvas.worldCamera : null;
                Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 offset = Vector3.Scale(bounds.extents,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                    Vector2 screen = view.WorldToScreenPoint(bounds.center + offset);
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, canvasCamera, out Vector2 local);
                    min = Vector2.Min(min, local);
                    max = Vector2.Max(max, local);
                }
                if (tutorialBaseMarker == null) tutorialBaseMarker = ObservatoryUi.Rect(parent, "Tutorial base marker", 0, 0, 0, 0);
                ObservatoryUi.Place(tutorialBaseMarker, parent.pivot, (min + max) * .5f, max - min);
                tutorialBaseMarker.pivot = Vector2.one * .5f;
                return tutorialBaseMarker;
            }
            return null;
        }

        private static RectTransform ActiveRect(Component component) =>
            component != null && component.gameObject.activeInHierarchy ? (RectTransform)component.transform : null;
    }
}
