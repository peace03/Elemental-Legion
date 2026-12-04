using TMPro;
using UnityEngine;

namespace ElementalLegion.Client.UI
{
    /// <summary>화면 왼쪽 위 가장자리에 서버 왕복 지연을 작게 표시한다. 측정은 ClientConnection이 맡는다.</summary>
    public sealed partial class CombatHud
    {
        [Header("핑 표시")]
        [SerializeField, Range(.5f, 5), Tooltip("서버 왕복 지연을 다시 재는 간격(초)입니다. 다음 접속부터 적용됩니다.")]
        private float pingIntervalSeconds = 1;
        [SerializeField, Tooltip("화면 왼쪽 위 모서리에서 오른쪽(x)·아래(y)로 띄우는 거리(Canvas 픽셀)입니다. 자원 패널 위의 여백(16) 안에 두세요.")]
        private Vector2 pingOffset = new Vector2(16, 1);
        [SerializeField, Range(8, 14), Tooltip("핑 글자 크기(Canvas 픽셀)입니다.")]
        private float pingFontSize = 11;
        [SerializeField, Tooltip("핑 글자 색입니다.")]
        private Color pingColor = new Color(1, 1, 1, .7f);
        private TMP_Text pingLabel;
        private int shownPing;

        internal float PingIntervalSeconds => pingIntervalSeconds;

        private void BuildPing(ObservatoryUi ui)
        {
            pingLabel = ui.Label(hudRect, "Ping", PingText(-1), pingFontSize, pingOffset.x, pingOffset.y, 90, 14, pingColor);
            pingLabel.textWrappingMode = TextWrappingModes.NoWrap;
            pingLabel.raycastTarget = false;
            shownPing = -1;
        }

        /// <summary>값이 바뀔 때만 문자열을 만든다. 음수는 측정값 없음이다.</summary>
        internal void ShowPing(int milliseconds)
        {
            if (pingLabel == null || milliseconds == shownPing) return;
            shownPing = milliseconds;
            pingLabel.text = PingText(milliseconds);
        }

        internal static string PingText(int milliseconds) => milliseconds < 0 ? "ping --ms" : $"ping {milliseconds:00}ms";
    }
}
