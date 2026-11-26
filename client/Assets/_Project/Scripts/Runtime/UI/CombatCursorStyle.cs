using UnityEngine;

namespace ElementalLegion.Client.UI
{
    internal enum CombatCursorIcon
    {
        System, Default, Move, Minimap, BuildAllowed, BuildBlocked, Ally, Enemy, Neutral
    }

    /// <summary>전장 커서 그림과 화살촉의 클릭 위치를 지정한다.</summary>
    public sealed class CombatCursorStyle : ScriptableObject
    {
        [SerializeField, Tooltip("그림 왼쪽 위에서 재는 화살촉의 클릭 위치입니다. 단위는 텍스처 픽셀입니다.")]
        private Vector2 hotspot = new Vector2(3, 3);
        [SerializeField, Tooltip("전장의 기본 포인터입니다.")] private Texture2D defaultCursor;
        [SerializeField, Tooltip("우클릭으로 분대 이동 지점을 지정할 때 표시합니다.")] private Texture2D move;
        [SerializeField, Tooltip("미니맵에서 카메라 위치를 조작할 때 표시합니다.")] private Texture2D minimap;
        [SerializeField, Tooltip("미리보기에서 건설 가능한 위치에 표시합니다.")] private Texture2D buildAllowed;
        [SerializeField, Tooltip("미리보기에서 건설할 수 없는 위치에 표시합니다.")] private Texture2D buildBlocked;
        [SerializeField, Tooltip("보이는 아군 원소 또는 시설을 가리킬 때 표시합니다.")] private Texture2D ally;
        [SerializeField, Tooltip("보이는 적 원소 또는 시설을 가리킬 때 표시합니다.")] private Texture2D enemy;
        [SerializeField, Tooltip("보이는 중립 원소를 가리킬 때 표시합니다.")] private Texture2D neutral;

        internal Texture2D TextureFor(CombatCursorIcon icon) => icon switch
        {
            CombatCursorIcon.Default => defaultCursor,
            CombatCursorIcon.Move => move,
            CombatCursorIcon.Minimap => minimap,
            CombatCursorIcon.BuildAllowed => buildAllowed,
            CombatCursorIcon.BuildBlocked => buildBlocked,
            CombatCursorIcon.Ally => ally,
            CombatCursorIcon.Enemy => enemy,
            CombatCursorIcon.Neutral => neutral,
            _ => null
        };

        internal Vector2 HotspotFor(Texture2D texture) => new Vector2(
            Mathf.Clamp(hotspot.x, 0, texture.width - 1), Mathf.Clamp(hotspot.y, 0, texture.height - 1));

        internal static CombatCursorIcon ForOwner(int owner, int player) => owner < 0 ? CombatCursorIcon.Neutral :
            owner == player ? CombatCursorIcon.Ally : CombatCursorIcon.Enemy;

        internal static CombatCursorIcon Select(CombatCursorIcon world, bool overUi, bool overMinimap, bool moving)
        {
            if (world == CombatCursorIcon.System) return world;
            if (overMinimap) return moving ? CombatCursorIcon.Move : CombatCursorIcon.Minimap;
            if (overUi) return CombatCursorIcon.Default;
            if (world == CombatCursorIcon.BuildAllowed || world == CombatCursorIcon.BuildBlocked) return world;
            return moving ? CombatCursorIcon.Move : world;
        }
    }
}
