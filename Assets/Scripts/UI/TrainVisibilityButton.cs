using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Localization;
using TrainManager.Trains;

namespace TrainManager.UI
{
    /// <summary>
    /// Кнопка в верхней панели: какие поезда видны на карте. Нажатие переключает по кругу
    /// «все → только выбранный → скрыты». Ветки и дороги не скрываются, только модельки поездов и маршруты в пути.
    /// Режим запоминается на телефоне (TrainLayer.Visibility).
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class TrainVisibilityButton : MonoBehaviour
    {
        private TMP_Text label;

        private void Awake()
        {
            label = GetComponentInChildren<TMP_Text>(true);
            GetComponent<Button>().onClick.AddListener(TrainLayer.CycleVisibility);
            TrainLayer.VisibilityChanged += Refresh;
            Loc.Changed += Refresh;
        }

        private void OnDestroy()
        {
            TrainLayer.VisibilityChanged -= Refresh;
            Loc.Changed -= Refresh;
        }

        private void OnEnable() => Refresh();

        private void Refresh()
        {
            if (label == null) return;
            switch (TrainLayer.Visibility)
            {
                case TrainLayer.TrainVisibility.SelectedOnly: label.text = Loc.T("trains_toggle.selected"); break;
                case TrainLayer.TrainVisibility.None: label.text = Loc.T("trains_toggle.none"); break;
                default: label.text = Loc.T("trains_toggle.all"); break;
            }
        }
    }
}
