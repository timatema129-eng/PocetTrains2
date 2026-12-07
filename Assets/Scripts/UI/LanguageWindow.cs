using System.Collections.Generic;
using UnityEngine;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Окно «Язык»: список языков игры, текущий отмечен галочкой. Открывается кнопкой с глобусом в верхней панели.
    /// Выбор сразу перерисовывает надписи (Loc.Changed) и запоминается на телефоне.
    /// </summary>
    public class LanguageWindow : MonoBehaviour
    {
        public RectTransform listContainer;
        public ListRow rowTemplate;

        private readonly List<ListRow> rows = new List<ListRow>();

        private void Awake()
        {
            if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
            Loc.Changed += Rebuild;
        }

        private void OnDestroy() => Loc.Changed -= Rebuild;

        private void OnEnable()
        {
            FontFallback.EnsureCjk();
            Rebuild();
        }

        private void Rebuild()
        {
            if (rowTemplate == null || listContainer == null) return;
            foreach (ListRow r in rows)
                if (r != null) Destroy(r.gameObject);
            rows.Clear();

            foreach (Loc.Language lang in Loc.Languages)
            {
                string code = lang.code;
                ListRow row = Instantiate(rowTemplate, listContainer);
                row.gameObject.SetActive(true);
                if (code == Loc.Current)
                    row.Set($"<color=#7ee07e>✓</color>  <b>{lang.nativeName}</b>");
                else
                    row.Set($"     {lang.nativeName}", Loc.T("language.choose"), () => Loc.SetLanguage(code));
                rows.Add(row);
            }
        }
    }
}
