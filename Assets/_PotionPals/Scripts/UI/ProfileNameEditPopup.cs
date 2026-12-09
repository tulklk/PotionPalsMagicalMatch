using System;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Player name editor: trimmed, 3–20 visible characters (Vietnamese diacritics count once), no line breaks, control
    /// characters or rich text. Save stays disabled while the input is invalid; the name is saved on Save.
    /// </summary>
    public sealed class ProfileNameEditPopup : MonoBehaviour
    {
        [SerializeField] private UIPopup popup;
        [SerializeField] private TMP_InputField input;
        [SerializeField] private TextMeshProUGUI validation;
        [SerializeField] private Button saveButton;
        [SerializeField] private Button cancelButton;

        public bool IsOpen => popup != null && popup.IsOpen;
        public TMP_InputField Input => input;
        public bool CanSave => saveButton != null && saveButton.interactable;
        public string ValidationText => validation != null ? validation.text : "";
        public event Action<string> Saved;

        void Awake()
        {
            if (input != null)
            {
                input.richText = false;
                if (input.textComponent != null) input.textComponent.richText = false;
                input.lineType = TMP_InputField.LineType.SingleLine;
                input.characterLimit = ProfileRules.MaxNameLength + 8; // grapheme count is the real limit (validated below)
                input.onValidateInput = (text, index, c) => ProfileRules.IsAllowedInputChar(c) ? c : '\0';
                input.onValueChanged.AddListener(_ => Validate());
                input.onSubmit.AddListener(_ => Save());
            }
            if (saveButton != null) saveButton.onClick.AddListener(Save);
            if (cancelButton != null) cancelButton.onClick.AddListener(Close);
        }

        public void Open(string current)
        {
            if (popup == null) return;
            popup.Show();
            if (input != null) { input.SetTextWithoutNotify(current ?? ""); input.caretPosition = input.text.Length; }
            Validate();
        }


        public NameError Validate()
        {
            var err = ProfileRules.ValidateName(input != null ? input.text : "", out _);
            if (saveButton != null) saveButton.interactable = err == NameError.None;
            if (validation != null)
            {
                validation.text = err switch
                {
                    NameError.Empty => Loc.T("profile_name_empty"),
                    NameError.TooShort => Loc.T("profile_name_short"),
                    NameError.TooLong => Loc.T("profile_name_long"),
                    NameError.InvalidCharacters => Loc.T("profile_name_invalid"),
                    _ => Loc.T("profile_name_hint"),
                };
                validation.color = err == NameError.None ? ProfileStyle.Lavender : new Color(1f, 0.62f, 0.62f);
            }
            return err;
        }

        public void Save()
        {
            if (!IsOpen || input == null || Validate() != NameError.None) return;
            var err = ProfileService.Rename(input.text);
            if (err == NameError.None)
            {
                ProfileRules.ValidateName(input.text, out var clean);
                Saved?.Invoke(clean);
                Close();
            }
            else if (validation != null) { validation.text = Loc.T("profile_name_failed"); validation.color = new Color(1f, 0.62f, 0.62f); }
        }

        public void Close() { if (popup != null) popup.Hide(); }
    }
}
