using PotionPals.Core;
using TMPro;
using UnityEngine;

namespace PotionPals.UI
{
    /// <summary>Static UI text bound to a <see cref="Loc"/> key; re-renders the moment the language changes.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TMP_Text))]
    public sealed class LocalizedText : MonoBehaviour
    {
        [SerializeField] private string key;
        private TMP_Text _text;

        public string Key => key;

        public void SetKey(string k) { key = k; Refresh(); }

        private void OnEnable()
        {
            Loc.Changed += Refresh;
            Refresh();
        }

        private void OnDisable() => Loc.Changed -= Refresh;

        public void Refresh()
        {
            if (_text == null) _text = GetComponent<TMP_Text>();
            if (_text != null && !string.IsNullOrEmpty(key)) _text.text = UIText.Normalize(Loc.T(key));
        }
    }
}
