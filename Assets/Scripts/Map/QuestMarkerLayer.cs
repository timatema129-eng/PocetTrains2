using System.Collections.Generic;
using UnityEngine;
using TMPro;
using TrainManager.Core;
using TrainManager.Data;

namespace TrainManager.Map
{
    /// <summary>
    /// Значки над городами: «!» — задание, голубой «■» — бокс, который можно забрать (07.12; редкий — фиолетовый).
    /// Копирует шаблон на каждое задание и бокс.
    /// </summary>
    public class QuestMarkerLayer : MonoBehaviour
    {
        public GameRoot root;
        public MapView map;
        public RectTransform template;
        public Vector2 offset = new Vector2(0f, 26f);
        [Tooltip("Сдвиг значка бокса (чтобы не закрывал «!» задания)")]
        public Vector2 boxOffset = new Vector2(22f, 26f);
        public Color commonBoxColor = new Color(0.5f, 0.82f, 1f);
        public Color rareBoxColor = new Color(0.78f, 0.55f, 1f);

        private readonly Dictionary<string, RectTransform> markers = new Dictionary<string, RectTransform>();
        private float nextRefresh;

        private void Start()
        {
            if (template != null) template.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (root == null || !root.IsReady || template == null || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.5f;

            var alive = new HashSet<string>();
            foreach (QuestInstance q in root.Quests.Active)
            {
                if (!map.TryGetStationPosition(q.cityId, out Vector2 pos)) continue;
                alive.Add(q.questId);
                RectTransform marker = GetMarker(q.questId, "Quest_" + q.questId, null, Color.clear);
                marker.anchoredPosition = pos + offset;
                marker.SetAsLastSibling();
            }

            foreach (BoxDrop d in root.BoxDrops.Drops)
            {
                if (!map.TryGetStationPosition(d.cityId, out Vector2 pos)) continue;
                alive.Add(d.dropId);
                BoxConfig box = root.BoxDrops.GetBox(d);
                bool rare = box != null && box.rarity == TrainRarity.Rare;
                RectTransform marker = GetMarker(d.dropId, "Box_" + d.dropId, "■", rare ? rareBoxColor : commonBoxColor);
                marker.anchoredPosition = pos + boxOffset;
                marker.SetAsLastSibling();
            }

            var gone = new List<string>();
            foreach (var pair in markers)
                if (!alive.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (string id in gone)
            {
                Destroy(markers[id].gameObject);
                markers.Remove(id);
            }
        }

        private RectTransform GetMarker(string id, string objectName, string text, Color color)
        {
            if (markers.TryGetValue(id, out RectTransform marker)) return marker;
            marker = Instantiate(template, template.parent);
            marker.name = objectName;
            marker.gameObject.SetActive(true);
            if (text != null)
            {
                TMP_Text label = marker.GetComponent<TMP_Text>();
                if (label != null)
                {
                    label.text = text;
                    label.color = color;
                }
            }
            markers.Add(id, marker);
            return marker;
        }
    }
}
