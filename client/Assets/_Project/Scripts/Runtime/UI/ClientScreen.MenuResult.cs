using System;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    internal sealed partial class ClientScreen
    {
        private void BuildCelestialExitConfirmation(string message, Action quit)
        {
            RectTransform dialog = ObservatoryUi.Panel(confirm, "Question", 0, 0, 444, 204, MenuUiArt.Surface);
            ObservatoryUi.Place(dialog, Vector2.one * .5f, Vector2.zero, new Vector2(444, 204));
            MenuUiArt.Frame(dialog, dialog: true);
            ui.Label(dialog, "Exit mark", "!", 28, 201, 6, 42, 34, MenuUiArt.Gold).alignment = TextAlignmentOptions.Center;
            ui.Label(dialog, "Question", message, 26, 22, 48, 400, 52, MenuUiArt.Text).alignment = TextAlignmentOptions.Center;
            var leave = ui.Button(dialog, "게임 종료", 43, 130, 166, 42, quit);
            MenuUiArt.Style(leave, primary: true);
            var cancel = ui.Button(dialog, "취소", 235, 130, 166, 42, CloseConfirmation, cue: "menu_cancel_back");
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(cancel.gameObject);
        }

        private void BuildCelestialResult(bool victory, Action restart, JourneyResultView journey, string backCaption)
        {
            MenuUiArt.ApplyBackdrop(backdropArt, victory ? "Nebula" : "Defeat");
            if (victory)
            {
                RectTransform sky = ObservatoryUi.Rect(canvas, "Planet and orbits", 0, 0, 0, 0);
                sky.anchorMin = new Vector2(.43f, .035f);
                sky.anchorMax = new Vector2(.975f, .965f);
                sky.offsetMin = sky.offsetMax = Vector2.zero;
                MenuUiArt.Orbits(sky);
                MenuUiArt.Planet(sky, ResultElement);
            }

            RectTransform card = Center("Defeat", 402, 466);
            ObservatoryUi.Place(card, new Vector2(.225f, .5f), Vector2.zero, new Vector2(402, 466));
            card.pivot = Vector2.one * .5f;
            card.anchoredPosition = Vector2.zero;
            MenuUiArt.Frame(card, dialog: true);
            if (!string.IsNullOrEmpty(ResultElement))
                MenuUiArt.Crest(ui, card, 77, 4, 248, 86, ResultElement);
            ui.Label(card, "Heading", victory ? "최후의 씨앗" : "탈락", 43, 10, 100, 382, 64, MenuUiArt.Gold)
                .alignment = TextAlignmentOptions.Center;
            ObservatoryUi.Panel(card, "Result rule", 58, 190, 286, 1.3f, MenuUiArt.Rule);
            ui.Label(card, "Summary", victory ? "성운 생존전 · 승리" : "원시핵이 붕괴했습니다", 24, 16, 215, 370, 51, MenuUiArt.Text)
                .alignment = TextAlignmentOptions.Center;
            if (journey.Id > 0)
                ui.Button(card, "여정 기록", 118, 292, 166, 40, () => OpenResultJourney(journey));
            var back = ui.Button(card, backCaption, 56, 362, 290, 54, restart, true, "play_again_confirmed");
            MenuUiArt.Style(back, primary: true);
            first = back;
        }

        private void OpenResultJourney(JourneyResultView journey)
        {
            if (confirm != null) return;
            foreach (Selectable control in canvas.GetComponentsInChildren<Selectable>()) control.interactable = false;
            confirm = ObservatoryUi.Panel(canvas, "Result journey overlay", 0, 0, 0, 0, new Color(.015f, .024f, .04f, .7f), true);
            ObservatoryUi.Fill(confirm);
            RectTransform dialog = ObservatoryUi.Panel(confirm, "Result journey", 0, 0, 570, 428, MenuUiArt.Surface);
            ObservatoryUi.Place(dialog, Vector2.one * .5f, Vector2.zero, new Vector2(570, 428));
            dialog.gameObject.AddComponent<MenuCanvasFit>().Initialize(canvas);
            MenuUiArt.Frame(dialog, dialog: true);
            ui.Label(dialog, "Heading", "여정 기록", 29, 27, 12, 380, 55, MenuUiArt.Gold);
            ObservatoryUi.Panel(dialog, "Journey rule", 27, 70, 516, 1.2f, MenuUiArt.Rule);
            BuildJourney(dialog, 92, 27, 516, false);
            journeyTotal.lineSpacing = journeySinceLast.lineSpacing = 6;
            ObserveJourney(journey);
            var close = ui.Button(dialog, "돌아가기", 187, 367, 196, 40, CloseConfirmation, cue: "menu_cancel_back");
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(close.gameObject);
        }
    }
}
