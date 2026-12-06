using TMPro;
using UnityEngine;

namespace TrainManager.Localization
{
    /// <summary>
    /// Постоянная надпись (кнопка, заголовок окна): берёт текст по ключу из Loc и обновляет его при смене языка.
    /// Сборщик сцены вешает её сам; для своей надписи — добавь компонент на объект с TMP_Text и впиши ключ.
    /// </summary>
    [RequireComponent(typeof(TMP_Text))]
    public class LocText : MonoBehaviour
    {
        [Tooltip("Ключ из Assets/Resources/Localization/strings.txt")]
        public string key;

        private TMP_Text text;

        private void Awake()
        {
            text = GetComponent<TMP_Text>();
            Refresh();
            Loc.Changed += Refresh;
        }

        private void OnDestroy() => Loc.Changed -= Refresh;

        public void Refresh()
        {
            if (text != null && !string.IsNullOrEmpty(key)) text.text = Loc.T(key);
        }
    }
}
