using System;
using System.Collections.Generic;
using System.Text;
using BoxCo.Data;
using BoxCo.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>Local diagnostics. Sections own text only; layout and palette stay in UXML and USS.</summary>
    public sealed class DebugHud
    {
        private readonly VisualElement _panel;
        private readonly PlayerInteractor _interactor;
        private readonly List<Action<Parcel>> _sections = new List<Action<Parcel>>();
        private bool _visible;
        private float _nextRefresh;

        public DebugHud(VisualElement panel, PlayerInteractor interactor)
        {
            _panel = panel;
            _interactor = interactor;
            if (_panel == null)
            {
                return;
            }

            _panel.pickingMode = PickingMode.Ignore;
            AddSection(_panel.Q<Label>("debug-parcel"), ParcelText);
            AddSection(_panel.Q<Label>("debug-jack"), JackText);
            MenuScreens.SetVisible(_panel, false);
        }

        public void AddSection(Label label, Func<Parcel, string> text)
        {
            if (label != null && text != null)
            {
                label.pickingMode = PickingMode.Ignore;
                _sections.Add(parcel => label.text = text(parcel));
            }
        }

        public void Update()
        {
            if (_panel == null)
            {
                return;
            }

            if (Keyboard.current != null && Keyboard.current.f2Key.wasPressedThisFrame)
            {
                _visible = !_visible;
                _nextRefresh = 0f;
                MenuScreens.SetVisible(_panel, _visible);
            }

            JackDriver driver = _interactor.GetComponent<JackDriver>();
            if (driver != null)
            {
                driver.LogMovementRefusals = _visible;
            }

            if (!_visible || Time.unscaledTime < _nextRefresh)
            {
                return;
            }

            _nextRefresh = Time.unscaledTime + 0.1f;
            Parcel parcel = _interactor.Focus != null ? _interactor.Focus : _interactor.Carrier.Carried;
            foreach (Action<Parcel> section in _sections)
            {
                section(parcel);
            }
        }

        private string JackText(Parcel parcel)
        {
            JackDriver driver = _interactor.GetComponent<JackDriver>();
            string refusal = driver != null ? driver.LastMovementRefusal : null;
            return "Рохля — последний отказ движения:\n" + (string.IsNullOrEmpty(refusal) ? "Нет" : refusal);
        }

        private static string ParcelText(Parcel parcel)
        {
            if (parcel == null)
            {
                return "Посылка: наведите прицел или возьмите в руки";
            }

            Vector3 size = parcel.Dimensions * 100f;
            string sizeClass = parcel.SizeClass switch
            {
                ParcelSize.Small => "малый",
                ParcelSize.Medium => "средний",
                _ => "большой"
            };
            string shape = parcel.Shape switch
            {
                ParcelShape.CompactCube => "компактный куб",
                ParcelShape.SmallRectangular => "малый прямоугольник",
                ParcelShape.Standard => "стандартная",
                ParcelShape.Long => "длинная",
                ParcelShape.Wide => "широкая",
                _ => "высокая"
            };
            string surface = "нет";
            if (parcel.Surface != null && SurfaceRegistry.Describe(parcel.Surface, out SurfaceKind kind, out int id))
            {
                surface = (kind == SurfaceKind.ParcelTop ? "посылка " : "поверхность ") + id;
            }

            var text = new StringBuilder();
            text.AppendLine($"Форма: {shape} ({(byte)parcel.Shape})");
            text.AppendLine($"Размер Ш×Г×В: {size.x:0.#}×{size.z:0.#}×{size.y:0.#} см");
            text.AppendLine($"Внутренний класс: {sizeClass}; масса: {parcel.Mass:0.##} кг");
            text.AppendLine($"Холод: {Yes(parcel.Storage == StorageKind.Cold)}; хрупкая: {Yes(parcel.Fragile)}; тяжёлая: {Yes(parcel.Heavy)}");
            text.AppendLine($"Мокрая: {Yes(parcel.Wet)}; смятая: {Yes(parcel.Crushed)}; открыта: {Yes(parcel.Opened)}");
            text.AppendLine($"Получатель: {parcel.RecipientName} ({parcel.Recipient})");
            text.AppendLine($"Имя напечатано: {Yes(parcel.NamePrinted)}; грань: {(parcel.NamePrinted ? Face(parcel.NameFace) : "нет")}");
            text.Append("Грани оттисков / разводов:");
            foreach (StampPrint print in parcel.Prints)
            {
                text.Append(' ').Append(Face(print.Face)).Append(print.IsSmudge ? " (развод)" : " (оттиск)");
            }
            if (parcel.Prints.Count == 0)
            {
                text.Append(" нет");
            }
            text.AppendLine();
            text.AppendLine($"На отправку: {Yes(parcel.IsOutbound)}");
            text.AppendLine($"Опора: {surface}; ячейка: {parcel.OriginCell.x}, {parcel.OriginCell.y}");
            text.AppendLine($"Поворот на опоре: {parcel.Orientation} ({parcel.Orientation * 90}°)");
            text.AppendLine($"Углы в мире: {parcel.transform.eulerAngles}");
            float cell = parcel.Dimensions.y / Mathf.Max(1, parcel.Footprint.y);
            text.AppendLine($"Высота стопки: {parcel.StackHeightCells} яч. ({parcel.StackHeightCells * cell:0.##} м)");
            text.Append($"Сетевой ID: {parcel.ObjectId}");
            return text.ToString();
        }

        private static string Yes(bool value) => value ? "да" : "нет";

        private static string Face(byte face) => face switch
        {
            0 => "+X", 1 => "−X", 2 => "+Y", 3 => "−Y", 4 => "+Z", _ => "−Z"
        };
    }
}
