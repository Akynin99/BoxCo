using System.Collections.Generic;
using BoxCo.Data;
using BoxCo.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>
    /// What clients at the window say, drawn over their heads.
    ///
    /// Part of the hud rather than text in the world, because the game has no world-space text at all and
    /// the interface is UI Toolkit everywhere (CLAUDE.md): each bubble is an element in a layer of the hud,
    /// moved every frame to where the client's head lands on the screen. That also keeps it readable at any
    /// distance and resolution, which a label on a quad in the street would not be.
    ///
    /// One bubble per client who has something to say; nothing is shown for somebody still walking in or
    /// waiting further back, so the code a player reads is always the one at the window.
    /// </summary>
    internal sealed class SpeechBubbles
    {
        private sealed class Bubble
        {
            public VisualElement Root;
            public VisualElement Chip;
            public Label ChipText;
            public Label Text;
        }

        private readonly VisualElement _layer;
        private readonly Dictionary<Customer, Bubble> _bubbles = new Dictionary<Customer, Bubble>();
        private readonly List<Customer> _gone = new List<Customer>();

        public SpeechBubbles(VisualElement layer)
        {
            _layer = layer;
        }

        public void Update(Camera camera, DepotGreyboxConfig greybox)
        {
            if (_layer == null || _layer.panel == null)
            {
                return;
            }

            foreach (Customer customer in Customer.All)
            {
                if (customer == null)
                {
                    continue;
                }

                if (!_bubbles.TryGetValue(customer, out Bubble bubble))
                {
                    bubble = Create();
                    _bubbles[customer] = bubble;
                }

                Place(bubble, customer, camera, greybox);
            }

            // Clients who have left: their bubble goes with them.
            _gone.Clear();
            foreach (KeyValuePair<Customer, Bubble> entry in _bubbles)
            {
                if (entry.Key == null || !Contains(entry.Key))
                {
                    _gone.Add(entry.Key);
                }
            }

            foreach (Customer customer in _gone)
            {
                _bubbles[customer].Root.RemoveFromHierarchy();
                _bubbles.Remove(customer);
            }
        }

        private void Place(Bubble bubble, Customer customer, Camera camera, DepotGreyboxConfig greybox)
        {
            string line = customer.SpokenLine;
            bool show = !string.IsNullOrEmpty(line) && camera != null && greybox != null;

            Vector3 head = Vector3.zero;
            if (show)
            {
                head = customer.transform.position + Vector3.up * greybox.customerSpeechHeight;
                Vector3 viewport = camera.WorldToViewportPoint(head);
                float distance = Vector3.Distance(camera.transform.position, head);

                // Behind the camera, off the screen, or too far to be heard.
                show = viewport.z > 0f && viewport.x > -0.1f && viewport.x < 1.1f && viewport.y > -0.1f
                       && viewport.y < 1.1f && distance <= greybox.customerSpeechDistance;
            }

            MenuScreens.SetVisible(bubble.Root, show);
            if (!show)
            {
                return;
            }

            Vector2 at = RuntimePanelUtils.CameraTransformWorldToPanel(_layer.panel, head, camera);
            bubble.Root.style.left = at.x;
            bubble.Root.style.top = at.y;
            bubble.Text.text = line;

            // The zone chip is the same colour as the tab on the box and the sign on the rack, so hearing
            // the code and finding the rack is one colour comparison.
            int zone = customer.SpokenZone;
            MenuScreens.SetVisible(bubble.Chip, zone >= 0);
            if (zone >= 0)
            {
                bubble.Chip.style.backgroundColor = greybox.ZoneColor(zone);
                bubble.ChipText.text = greybox.ZoneLabel(zone);
            }
        }

        private Bubble Create()
        {
            var root = new VisualElement();
            root.AddToClassList("speech-bubble");
            root.pickingMode = PickingMode.Ignore;

            var chip = new VisualElement();
            chip.AddToClassList("speech-chip");
            var chipText = new Label();
            chipText.AddToClassList("speech-chip-text");
            chip.Add(chipText);

            var text = new Label();
            text.AddToClassList("speech-text");

            root.Add(chip);
            root.Add(text);
            _layer.Add(root);

            return new Bubble { Root = root, Chip = chip, ChipText = chipText, Text = text };
        }

        private static bool Contains(Customer customer)
        {
            foreach (Customer present in Customer.All)
            {
                if (present == customer)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
