using System;
using ElementalLegion.Shared.Net;
using UnityEngine;

namespace ElementalLegion.Client.Bootstrap
{
    public sealed partial class ClientBootstrap
    {
        private ulong openingId;
        private bool openingCinematic, openingReadySent, openingPresentationAborted, openingEntryAudioPending;
        private bool OpeningInProgress => connection?.OpeningBlocksPlay == true;
        private bool OpeningHidesBattlefieldUi => OpeningInProgress && !connection.Resumed;

        private bool TickOpening()
        {
            if (!OpeningInProgress)
            {
                if (openingId != 0)
                {
                    ResetOpening();
                    hud.BlockInput(!Application.isFocused || GameplayInputBlocked);
                }
                if (openingEntryAudioPending && !connection.IsMigrating)
                {
                    openingEntryAudioPending = false;
                    BeginBattleAudio(firstConnection: true);
                }
                return false;
            }

            MatchOpeningState opening = connection.Opening;
            if (openingId != opening.Id)
            {
                ResetOpening();
                openingId = opening.Id;
                openingCinematic = OpeningHidesBattlefieldUi;
                if (openingCinematic)
                {
                    hud.SetOpeningHidden(true);
                    chat?.SetOpeningHidden(true);
                }
                CancelInputGestures();
                hud.BlockInput(true);
            }

            if (!openingCinematic) return true;
            if (connection.IsMigrating || connection.Resumed) AbortOpeningPresentation();
            if (openingPresentationAborted) return true;

            GameplayFrame frame = connection.Gameplay.State;
            bool confirm;
            try
            {
                // 준비 중에는 첫 장면을 고정하고, 예약 이후에는 서버가 정한 경과 시각에서 바로 그립니다.
                presentation.RenderOpening(timeline, connection.PlayerId, frame, (float)connection.OpeningElapsedSeconds);
                confirm = !openingReadySent && opening.Phase == MatchOpeningPhase.Preparing &&
                    flow?.BattlefieldLoading != true && prediction.Ready && presentation.OpeningReady(timeline, connection.PlayerId, frame);
            }
            catch (Exception error)
            {
                Debug.LogWarning($"게임 시작 연출을 중단합니다. {error.Message}", this);
                AbortOpeningPresentation();
                return true;
            }

            if (confirm)
            {
                openingReadySent = true;
                connection.ConfirmOpeningReady();
            }
            return true;
        }

        private void AbortOpeningPresentation()
        {
            if (openingPresentationAborted) return;
            openingPresentationAborted = true;
            presentation.EndOpening();
        }

        private void ResetOpening()
        {
            if (openingId == 0) return;
            if (openingCinematic)
            {
                AbortOpeningPresentation();
                hud.SetOpeningHidden(false);
                chat?.SetOpeningHidden(false);
            }
            openingId = 0;
            openingCinematic = openingReadySent = openingPresentationAborted = false;
        }
    }
}
