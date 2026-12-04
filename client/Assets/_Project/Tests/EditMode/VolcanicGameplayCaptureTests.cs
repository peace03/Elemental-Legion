using System;
using System.Collections;
using ElementalLegion.Client.Editor;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace ElementalLegion.Client.Tests
{
    /// <summary>PlayMode의 실제 전장 프리팹과 중앙 통과 시뮬레이션을 캡처한다.</summary>
    public sealed class VolcanicGameplayCaptureTests
    {
        [UnityTest]
        public IEnumerator CaptureWalkableGroundInPlayMode()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("그래픽 장치가 없는 -nographics 실행에서는 렌더 검사를 건너뜁니다.");
            yield return new EnterPlayMode();
            Exception failure = null;
            try { UiPreviewRenderer.CaptureWalkableGameplay(); }
            catch (Exception exception) { failure = exception; }
            if (failure == null)
            {
                IEnumerator probe = UiPreviewRenderer.CaptureVolcanicMotionProbe();
                bool running = true;
                while (running)
                {
                    try { running = probe.MoveNext(); }
                    catch (Exception exception) { failure = exception; running = false; }
                    if (running) yield return probe.Current;
                }
                (probe as IDisposable)?.Dispose();
            }
            yield return new ExitPlayMode();
            Assert.That(failure, Is.Null, failure?.ToString());
        }
    }
}
