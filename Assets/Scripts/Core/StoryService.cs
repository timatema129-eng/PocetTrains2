using System.Collections.Generic;
using UnityEngine;
using TrainManager.Data;
using TrainManager.Trains;

namespace TrainManager.Core
{
    /// <summary>
    /// Сюжетные события (пакет 5): когда показать диалог персонажа. Каждый диалог — один раз (GameState.seenDialogues).
    /// - Дядя Стен (старый друг Дяди) — после первой поломки любого поезда, объясняет ТО;
    /// - Дядя — когда открылась механика metro (метро в Москве).
    /// Диалог встаёт в очередь (Pending), окно DialogueWindow показывает его, когда игра готова.
    /// </summary>
    public class StoryService
    {
        public struct Request
        {
            public DialogueData dialogue;
            /// <summary>Поезд, о котором речь (для подсветки ТО в окне поезда), может быть пустым.</summary>
            public string trainId;
            /// <summary>true — повтор из окна заданий, отметку «видел» не трогать.</summary>
            public bool replay;
        }

        private readonly GameState state;
        private readonly Queue<Request> pending = new Queue<Request>();

        public StoryService(GameState state, GameEvents events)
        {
            this.state = state;
            if (state.seenDialogues == null) state.seenDialogues = new List<string>();
            events.TrainConditionChanged += OnTrainConditionChanged;
            events.FeatureUnlocked += OnFeatureUnlocked;
        }

        public bool HasSeen(string dialogueId) => state.seenDialogues.Contains(dialogueId);

        public IReadOnlyList<string> Seen => state.seenDialogues;

        public bool HasPending => pending.Count > 0;

        public bool TryTake(out Request request)
        {
            if (pending.Count == 0) { request = default; return false; }
            request = pending.Dequeue();
            return true;
        }

        /// <summary>Отметить показанным (вызывает окно по «Понятно»).</summary>
        public void MarkSeen(string dialogueId)
        {
            if (string.IsNullOrEmpty(dialogueId) || HasSeen(dialogueId)) return;
            state.seenDialogues.Add(dialogueId);
        }

        /// <summary>Показать ещё раз (кнопка в окне заданий, вкладка «Сюжет»).</summary>
        public void Replay(string dialogueId)
        {
            DialogueData d = Dialogues.Get(dialogueId);
            if (d != null) pending.Enqueue(new Request { dialogue = d, replay = true });
        }

        /// <summary>Поставить диалог в очередь, если он ещё не показан и не стоит в очереди.</summary>
        public void Trigger(string dialogueId, string trainId = null)
        {
            if (HasSeen(dialogueId)) return;
            foreach (Request r in pending)
                if (r.dialogue != null && r.dialogue.id == dialogueId) return;
            DialogueData d = Dialogues.Get(dialogueId);
            if (d == null) return;
            pending.Enqueue(new Request { dialogue = d, trainId = trainId });
            Debug.Log($"[Story] Диалог {dialogueId} в очереди");
        }

        private void OnTrainConditionChanged(TrainInstance train)
        {
            if (train == null || train.breakdown == BreakdownState.None) return;
            Trigger(Dialogues.StenMaintenance, train.instanceId);
        }

        private void OnFeatureUnlocked(string featureId)
        {
            if (featureId == ContinentFeatures.Metro) Trigger(Dialogues.UncleMetro);
        }
    }
}
