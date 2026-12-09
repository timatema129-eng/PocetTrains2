using TMPro;
using UnityEngine;
using TrainManager.Core;

namespace TrainManager.UI
{
    /// <summary>
    /// Кружок с числом на кнопке «Задания» (пакет 5, Ф-5): сколько сейчас ивентов и побочных заданий.
    /// На кнопке «Достижения» (пакет 6) — сколько наград ждут «Забрать».
    /// Висит на самой кнопке нижней панели (она всегда активна), окно заданий для этого открывать не нужно.
    /// </summary>
    public class QuestBadge : MonoBehaviour
    {
        public GameRoot root;
        public GameObject badge;
        public TMP_Text count;
        [Tooltip("false — задания (ивенты + побочные), true — достижения, которые ждут «Забрать»")]
        public bool achievements;

        private float nextRefresh;
        private int shown = -1;

        private void Update()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.5f;
            int n;
            if (achievements) n = root != null && root.IsReady && root.Achievements != null ? root.Achievements.ReadyCount() : 0;
            else
            {
                QuestWindow.Count(root, out _, out int side, out int timed);
                n = side + timed;
            }
            if (n == shown) return;
            shown = n;
            if (badge != null) badge.SetActive(n > 0);
            if (count != null) count.text = n > 99 ? "99+" : n.ToString();
        }
    }
}
