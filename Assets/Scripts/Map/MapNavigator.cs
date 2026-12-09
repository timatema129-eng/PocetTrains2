using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TrainManager.Core;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace TrainManager.Map
{
    /// <summary>
    /// Перемещение по карте мира: перетаскивание (через ScrollRect),
    /// колесо мыши и щипок двумя пальцами — масштаб. При запуске карта центрируется на поезде.
    /// Висит на объекте-окне карты (viewport), content — сама карта.
    /// </summary>
    public class MapNavigator : MonoBehaviour
    {
        public ScrollRect scroll;
        public RectTransform content;
        public GameRoot root;

        [Min(0.05f)] public float minScale = 0.22f;
        [Min(0.1f)] public float maxScale = 2.5f;
        [Min(0.1f)] public float startScale = 1f;
        [Tooltip("Насколько меняется масштаб за один щелчок колеса")]
        [Min(1.01f)] public float wheelStep = 1.15f;

        [Tooltip("Выбор поезда: при смене выбранного поезда карта плавно едет к нему")]
        public TrainManager.UI.TrainSelection selection;
        [Tooltip("Сколько секунд карта едет к поезду")]
        [Min(0.05f)] public float flyDuration = 0.4f;

        // Плавный перелёт карты (FlyTo)
        private bool flying;
        private Vector2 flyFrom, flyTo;
        private float flyTime;

        private float lastPinchDistance = -1f;
        private bool pinchBlocked;
        private readonly List<RaycastResult> hits = new List<RaycastResult>();

        private void Start()
        {
            if (content == null) return;

            content.localScale = Vector3.one * Mathf.Clamp(startScale, minScale, maxScale);
            CenterOnTrain();
        }

        /// <summary>Поставить в центр экрана город, где стоит (или откуда едет) первый поезд.</summary>
        public void CenterOnTrain()
        {
            if (root == null || !root.IsReady) return;

            TrainInstance train = root.Trains.GetTrainByIndex(0);
            if (train == null) return;

            root.Trains.GetPosition(train, out string cityId, out _, out _);
            var city = root.Database.GetCity(cityId);
            if (city != null) CenterOn(city.mapPosition);
        }

        /// <summary>Поставить точку карты в центр экрана.</summary>
        public void CenterOn(Vector2 mapPosition)
        {
            flying = false;
            content.anchoredPosition = -mapPosition * content.localScale.x;
        }

        /// <summary>Плавно (за flyDuration) поставить точку карты в центр экрана. Касание карты прерывает перелёт.</summary>
        public void FlyTo(Vector2 mapPosition)
        {
            if (content == null) return;
            flyFrom = content.anchoredPosition;
            flyTo = -mapPosition * content.localScale.x;
            flyTime = 0f;
            flying = true;
        }

        /// <summary>Где поезд на карте сейчас: город стоянки или точка между городами в пути.</summary>
        public bool TryGetTrainPosition(TrainInstance train, out Vector2 mapPosition)
        {
            mapPosition = Vector2.zero;
            if (root == null || !root.IsReady || train == null || train.inDepot) return false;
            root.Trains.GetPosition(train, out string fromId, out string toId, out float t);
            var from = root.Database.GetCity(fromId);
            var to = root.Database.GetCity(toId);
            if (from == null) return false;
            mapPosition = to != null ? Vector2.Lerp(from.mapPosition, to.mapPosition, t) : from.mapPosition;
            return true;
        }

        /// <summary>Плавно показать поезд (выбранный, из плашки статуса, при переключении).</summary>
        public void FlyToTrain(TrainInstance train)
        {
            if (TryGetTrainPosition(train, out Vector2 p)) FlyTo(p);
        }

        private void OnEnable()
        {
            if (selection != null) selection.Changed += FlyToTrain;
        }

        private void OnDisable()
        {
            if (selection != null) selection.Changed -= FlyToTrain;
        }

        private void UpdateFlight()
        {
            if (!flying) return;
            // Игрок тронул карту — перелёт отменяется, карта остаётся под пальцем
            if (flyTime > 0.05f && PointerPressed())
            {
                flying = false;
                return;
            }
            flyTime += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(flyTime / flyDuration);
            k = k * k * (3f - 2f * k); // плавно разгоняется и тормозит
            if (scroll != null) scroll.StopMovement();
            content.anchoredPosition = Vector2.Lerp(flyFrom, flyTo, k);
            if (k >= 1f) flying = false;
        }

        /// <summary>Палец на экране или нажата левая кнопка мыши (новая система ввода).</summary>
        private static bool PointerPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null && Mouse.current.leftButton.isPressed) return true;
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed) return true;
#endif
            return false;
        }

        private void Update()
        {
            if (content == null) return;
            UpdateFlight();
#if ENABLE_INPUT_SYSTEM
            HandleWheel();
            HandlePinch();
#endif
        }

#if ENABLE_INPUT_SYSTEM
        private void HandleWheel()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            float wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) < 0.01f) return;

            Vector2 position = mouse.position.ReadValue();
            // Курсор над окном/панелью — колесо прокручивает меню, карту не трогаем
            if (!IsOverMap(position)) return;

            ZoomAt(position, wheel > 0f ? wheelStep : 1f / wheelStep);
        }

        private void HandlePinch()
        {
            Touchscreen screen = Touchscreen.current;
            if (screen == null) return;

            int count = 0;
            Vector2 p0 = Vector2.zero, p1 = Vector2.zero;
            foreach (var touch in screen.touches)
            {
                if (!touch.press.isPressed) continue;
                if (count == 0) p0 = touch.position.ReadValue();
                else if (count == 1) p1 = touch.position.ReadValue();
                count++;
            }

            if (count < 2)
            {
                lastPinchDistance = -1f;
                pinchBlocked = false;
                if (scroll != null) scroll.enabled = true;
                return;
            }

            // Щипок начался над окном — это не карте
            if (lastPinchDistance < 0f && !pinchBlocked && !IsOverMap((p0 + p1) * 0.5f))
                pinchBlocked = true;
            if (pinchBlocked) return;

            // Пока два пальца — не перетаскиваем, только масштабируем
            if (scroll != null)
            {
                scroll.StopMovement();
                scroll.enabled = false;
            }

            float distance = Vector2.Distance(p0, p1);
            if (lastPinchDistance > 0f && distance > 0f)
                ZoomAt((p0 + p1) * 0.5f, distance / lastPinchDistance);
            lastPinchDistance = distance;
        }
#endif

        /// <summary>
        /// Точка экрана над картой, а не над окном, панелью или кнопкой интерфейса.
        /// Самый верхний объект интерфейса под точкой должен лежать внутри окна карты.
        /// </summary>
        public bool IsOverMap(Vector2 screenPosition)
        {
            EventSystem system = EventSystem.current;
            if (system == null) return true;

            var data = new PointerEventData(system) { position = screenPosition };
            hits.Clear();
            system.RaycastAll(data, hits);
            if (hits.Count == 0) return true;
            return hits[0].gameObject != null && hits[0].gameObject.transform.IsChildOf(transform);
        }

        /// <summary>Изменить масштаб так, чтобы точка под курсором/пальцами осталась на месте.</summary>
        public void ZoomAt(Vector2 screenPosition, float factor)
        {
            float oldScale = content.localScale.x;
            float newScale = Mathf.Clamp(oldScale * factor, minScale, maxScale);
            if (Mathf.Approximately(newScale, oldScale)) return;

            RectTransformUtility.ScreenPointToLocalPointInRectangle(content, screenPosition, null, out Vector2 before);
            content.localScale = Vector3.one * newScale;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(content, screenPosition, null, out Vector2 after);
            content.anchoredPosition += (after - before) * newScale;
        }
    }
}
