using UnityEngine;
using TrainManager.Core;
using TrainManager.Map;

namespace TrainManager.Trains
{
    /// <summary>
    /// Картинка (моделька) поезда на карте. Сама ничего не считает: где её поставить, показывать ли
    /// и в какую сторону развернуть, решает TrainLayer (по данным TrainService).
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class TrainView : MonoBehaviour
    {
        public GameRoot root;
        public MapView map;

        [Tooltip("instanceId поезда (выставляет TrainLayer)")]
        public string trainId;

        [Tooltip("Не используется: раздвигает поезда TrainLayer")]
        public Vector2 offset;

        public RectTransform Rect => (RectTransform)transform;

        private UnityEngine.UI.Image image;
        /// <summary>Картинка поезда (кэш, чтобы не вызывать GetComponent каждый кадр).</summary>
        public UnityEngine.UI.Image Image => image != null ? image : (image = GetComponent<UnityEngine.UI.Image>());
    }
}
