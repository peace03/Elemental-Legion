using ElementalLegion.Shared.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    public sealed partial class CombatHud
    {
        /// <summary>
        /// 튜토리얼 목표에 맞는 HUD 사각형을 돌려준다. 강조할 HUD가 없거나 아직 만들지 않았으면 null이다.
        /// 표시만 읽으며 HUD 상태를 바꾸지 않는다.
        /// </summary>
        internal RectTransform TutorialTarget(TutorialObjective objective)
        {
            switch (objective)
            {
                case TutorialObjective.MinimapCamera:
                    return mapPanel;
                case TutorialObjective.BaseFocus:
                    return baseFocusLabel != null ? ActiveRect(baseFocusLabel.GetComponentInParent<Button>()) : null;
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
                case TutorialObjective.UpgradeBase:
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

        private static RectTransform ActiveRect(Component component) =>
            component != null && component.gameObject.activeInHierarchy ? (RectTransform)component.transform : null;
    }
}
