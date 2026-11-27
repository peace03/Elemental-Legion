using System.Collections.Generic;
using ElementalLegion.Shared.Sim;
using UnityEngine;

namespace ElementalLegion.Client.UI
{
    /// <summary>전장 모델을 렌더한 카드 이미지에 접근한다.</summary>
    internal static class BattlePortraits
    {
        private const string Root = "BattlePortraits/";
        private static readonly Dictionary<BuildingKind, Sprite> Facilities = new Dictionary<BuildingKind, Sprite>();

        internal static Sprite Element(string id) => Resources.Load<Sprite>(Root + "Elements/" + id);

        internal static Sprite Facility(BuildingKind kind)
        {
            if (Facilities.TryGetValue(kind, out Sprite portrait) && portrait != null) return portrait;
            portrait = Resources.Load<Sprite>(Root + "Facilities/" + kind);
            if (portrait != null) Facilities[kind] = portrait;
            return portrait;
        }
    }
}
