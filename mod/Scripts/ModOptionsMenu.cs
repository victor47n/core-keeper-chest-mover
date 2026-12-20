// GENERATED from shared/ModOptionsMenu.cs by tools/sync-shared.ps1: edit the shared file, not this copy.
// Shared by every mod in this folder: edit shared/ModOptionsMenu.cs, then run
// tools/sync-shared.ps1, which copies it into each mod's Scripts with the mod's own namespace.
//
// In-game options for a script-only mod, without Harmony or an AssetBundle:
// - Options > Interface gets one entry per mod (its title) that opens the mod's own submenu.
//   MenuManager.PushMenu takes a menu object, so nothing has to be patched to reach it.
// - The submenu is a copy of the Interface menu, emptied, holding the mod's options.
// - The game has no generic option class: every option is its own class
//   (RadicalOptionsMenuOption_ShowDamageNumbers, ...). Each of ours is a copy of "Show damage
//   numbers" with its game script swapped for ours (same base class, RadicalMenuOption); the
//   serialized fields (label, value text, collider, effects) are carried over with JsonUtility.
// - Texts: Brazilian Portuguese when the game is in Portuguese, English otherwise.
//
// Usage, from the mod's IMod:
//   Init():   ModOptionsMenu.Register("Door Keeper", "Door Keeper", new[] {
//                 ModMenuOption.Toggle("Doors", "Portas", () => entry.Value, v => entry.Value = v), ... });
//   Update(): ModOptionsMenu.Update();
//
// Nothing here may use System.Reflection (the game refuses the whole mod): see CLAUDE.md.
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChestMoverOptions
{
    public sealed class ModMenuOption
    {
        public string English;
        public string Portuguese;
        // On/off option.
        public System.Func<bool> GetBool;
        public System.Action<bool> SetBool;
        // Option that cycles through a list of values.
        public float[] Values;
        public System.Func<float> GetValue;
        public System.Action<float> SetValue;
        public string FormatEnglish = "{0}";
        public string FormatPortuguese = "{0}";

        // Button: just a label, no value text; runs an action when activated (for example "Restore defaults").
        public System.Action OnPress;

        // Key / controller button picker: the value is the name stored in the mod's config (a Unity KeyCode name,
        // or a controller button name such as RightStickButton). Activating it waits for the next key or button.
        public System.Func<string> GetBinding;
        public System.Action<string> SetBinding;
        public bool IsPad;

        public bool IsToggle => GetBool != null;
        public bool IsButton => OnPress != null;
        public bool IsBinding => GetBinding != null;

        public static ModMenuOption Key(string english, string portuguese,
            System.Func<string> get, System.Action<string> set)
        {
            return new ModMenuOption { English = english, Portuguese = portuguese, GetBinding = get, SetBinding = set };
        }

        public static ModMenuOption PadButton(string english, string portuguese,
            System.Func<string> get, System.Action<string> set)
        {
            return new ModMenuOption { English = english, Portuguese = portuguese, GetBinding = get, SetBinding = set, IsPad = true };
        }

        public static ModMenuOption Button(string english, string portuguese, System.Action onPress)
        {
            return new ModMenuOption { English = english, Portuguese = portuguese, OnPress = onPress };
        }

        public static ModMenuOption Toggle(string english, string portuguese,
            System.Func<bool> get, System.Action<bool> set)
        {
            return new ModMenuOption { English = english, Portuguese = portuguese, GetBool = get, SetBool = set };
        }

        // format: "{0} tiles" / "{0} blocos"; the value is written with up to two decimals.
        public static ModMenuOption Choice(string english, string portuguese, float[] values,
            string formatEnglish, string formatPortuguese, System.Func<float> get, System.Action<float> set)
        {
            return new ModMenuOption
            {
                English = english, Portuguese = portuguese, Values = values, GetValue = get, SetValue = set,
                FormatEnglish = formatEnglish ?? "{0}", FormatPortuguese = formatPortuguese ?? "{0}",
            };
        }

        public string Label => ModOptionsMenu.Text(English, Portuguese);

        // Index of the listed value closest to the current one.
        public int CurrentIndex()
        {
            float current = GetValue();
            int best = 0;
            for (int i = 1; i < Values.Length; i++)
            {
                if (Mathf.Abs(Values[i] - current) < Mathf.Abs(Values[best] - current))
                {
                    best = i;
                }
            }
            return best;
        }

        public string ValueText()
        {
            float value = Values[CurrentIndex()];
            string number = value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            if (ModOptionsMenu.IsPortuguese())
            {
                number = number.Replace('.', ',');
            }
            return string.Format(ModOptionsMenu.Text(FormatEnglish, FormatPortuguese), number);
        }
    }

    public static class ModOptionsMenu
    {
        private sealed class Registration
        {
            public string TitleEnglish;
            public string TitlePortuguese;
            public ModMenuOption[] Options;
            public RadicalMenu Submenu;
            public string Title => Text(TitleEnglish, TitlePortuguese);
        }

        private static readonly List<Registration> Registrations = new List<Registration>();
        private static RadicalMenu _injectedInto;
        private static float _nextTry;
        private static int _failures;
        private const int MaxFailures = 3;

        public static void Register(string titleEnglish, string titlePortuguese, ModMenuOption[] options)
        {
            Registrations.Add(new Registration
            {
                TitleEnglish = titleEnglish, TitlePortuguese = titlePortuguese, Options = options,
            });
            _injectedInto = null; // add it on the next Update
        }

        public static bool IsPortuguese()
        {
            string language = Manager.prefs != null ? Manager.prefs.language : null;
            if (string.IsNullOrEmpty(language))
            {
                return false;
            }
            language = language.ToLowerInvariant();
            return language.StartsWith("pt") || language.Contains("portuguese");
        }

        // English unless the game is set to Portuguese.
        public static string Text(string english, string portuguese)
        {
            return IsPortuguese() && !string.IsNullOrEmpty(portuguese) ? portuguese : english;
        }

        // Redraws every option of every registered submenu (after a button changed several values).
        public static void RefreshOptions()
        {
            foreach (Registration registration in Registrations)
            {
                if (registration.Submenu == null)
                {
                    continue;
                }
                foreach (RadicalMenuOption entry in registration.Submenu.menuOptions)
                {
                    ModMenuValueOption option = entry as ModMenuValueOption;
                    if (option != null)
                    {
                        option.Refresh();
                    }
                }
            }
        }

        // ---- key / controller button capture ----

        private static readonly string[] PadNames =
        {
            "A", "B", "X", "Y", "LeftBumper", "RightBumper", "Back", "Start",
            "LeftStickButton", "RightStickButton", "DPadUp", "DPadDown", "DPadLeft", "DPadRight",
        };
        private const float CaptureSeconds = 10f;

        private static ModMenuOption _capturing;
        private static bool _armed;
        private static float _captureStart;
        private static int _endedFrame = -1;

        // True while waiting for a key or button, and for the rest of the frame in which one was picked:
        // the mods ignore their own shortcuts then, so picking F does not also toggle the mod.
        public static bool Capturing => _capturing != null || _endedFrame == UnityEngine.Time.frameCount;

        public static void BeginCapture(ModMenuOption option)
        {
            _capturing = option;
            _armed = false; // starts after every key and button was released (the one that opened it)
            _captureStart = UnityEngine.Time.unscaledTime;
        }

        private static void EndCapture()
        {
            _capturing = null;
            _endedFrame = UnityEngine.Time.frameCount;
            RefreshOptions();
        }

        // What the option's value line shows.
        public static string BindingText(ModMenuOption option)
        {
            if (_capturing == option)
            {
                return option.IsPad ? Text("Press a button...", "Aperte um botão...") : Text("Press a key...", "Aperte uma tecla...");
            }
            string value = option.GetBinding();
            if (string.IsNullOrEmpty(value) || value == "None")
            {
                return Text("none", "nenhuma");
            }
            if (option.IsPad)
            {
                switch (value)
                {
                    case "RightStickButton": return "R3";
                    case "LeftStickButton": return "L3";
                    case "LeftBumper": return "LB";
                    case "RightBumper": return "RB";
                }
            }
            return value;
        }

        private static IList<Rewired.Joystick> Joysticks()
        {
            try
            {
                return Rewired.ReInput.isReady ? Rewired.ReInput.controllers.Joysticks : null;
            }
            catch (System.Exception)
            {
                return null;
            }
        }

        private static Rewired.IControllerTemplateButton PadButtonByName(Rewired.IGamepadTemplate pad, string name)
        {
            switch (name)
            {
                case "A": return pad.a;
                case "B": return pad.b;
                case "X": return pad.x;
                case "Y": return pad.y;
                case "LeftBumper": return pad.leftBumper;
                case "RightBumper": return pad.rightBumper;
                case "Back": return pad.back;
                case "Start": return pad.start;
                case "LeftStickButton": return pad.leftStick.press;
                case "RightStickButton": return pad.rightStick.press;
                case "DPadUp": return pad.dPad.up;
                case "DPadDown": return pad.dPad.down;
                case "DPadLeft": return pad.dPad.left;
                case "DPadRight": return pad.dPad.right;
                default: return null;
            }
        }

        // The controller button held down right now (first one found), or null.
        private static string PadDown()
        {
            IList<Rewired.Joystick> joysticks = Joysticks();
            if (joysticks == null)
            {
                return null;
            }
            foreach (Rewired.Joystick joystick in joysticks)
            {
                Rewired.IGamepadTemplate pad = joystick.GetTemplate<Rewired.IGamepadTemplate>();
                if (pad == null)
                {
                    continue;
                }
                foreach (string name in PadNames)
                {
                    Rewired.IControllerTemplateButton button = PadButtonByName(pad, name);
                    if (button != null && button.value)
                    {
                        return name;
                    }
                }
            }
            return null;
        }

        private static bool KeyDown(KeyCode key)
        {
            try
            {
                return Input.GetKeyDown(key);
            }
            catch (System.Exception)
            {
                return false;
            }
        }

        private static void UpdateCapture()
        {
            if (_capturing == null)
            {
                return;
            }
            if (UnityEngine.Time.unscaledTime - _captureStart > CaptureSeconds)
            {
                EndCapture(); // nobody pressed anything: keep the old value
                return;
            }
            if (!_armed)
            {
                if (Input.anyKey || PadDown() != null)
                {
                    return;
                }
                _armed = true;
            }
            if (KeyDown(KeyCode.Escape))
            {
                EndCapture();
                return;
            }
            if (KeyDown(KeyCode.Delete))
            {
                _capturing.SetBinding(_capturing.IsPad ? "" : "None");
                EndCapture();
                return;
            }
            if (_capturing.IsPad)
            {
                string button = PadDown();
                if (button != null)
                {
                    _capturing.SetBinding(button);
                    EndCapture();
                }
                return;
            }
            // Keyboard keys only (8 to 322): mouse buttons are not offered, they click the menu.
            for (int i = 8; i < 323; i++)
            {
                if (i == (int)KeyCode.Escape || i == (int)KeyCode.Delete)
                {
                    continue;
                }
                if (KeyDown((KeyCode)i))
                {
                    _capturing.SetBinding(((KeyCode)i).ToString());
                    EndCapture();
                    return;
                }
            }
        }

        // Call every frame from IMod.Update. Cheap: it only looks once a second until the menu exists.
        public static void Update()
        {
            UpdateCapture();
            if (Registrations.Count == 0 || _failures >= MaxFailures || UnityEngine.Time.unscaledTime < _nextTry)
            {
                return;
            }
            _nextTry = UnityEngine.Time.unscaledTime + 1f;
            try
            {
                if (Manager.main == null || Manager.menu == null)
                {
                    return;
                }
                RadicalMenu menu = Manager.menu.uiOptionsMenu;
                if (menu == null || menu == _injectedInto)
                {
                    return;
                }
                foreach (Registration registration in Registrations)
                {
                    Inject(menu, registration);
                }
                _injectedInto = menu;
            }
            catch (System.Exception e)
            {
                _failures++;
                Debug.LogWarning($"[ModOptionsMenu] could not add options ({_failures}/{MaxFailures}): {e}");
            }
        }

        private static void Inject(RadicalMenu uiMenu, Registration registration)
        {
            Transform uiScroll = uiMenu.transform.Find("Options/Scroll");
            if (uiScroll == null)
            {
                throw new System.Exception("UI options menu has no Options/Scroll");
            }
            RadicalMenuOption template = FindTemplate(uiMenu);
            if (template == null)
            {
                throw new System.Exception("no on/off option found in the UI options menu");
            }

            // The submenu: a copy of the Interface menu without its options.
            if (registration.Submenu != null)
            {
                Object.Destroy(registration.Submenu.gameObject);
            }
            GameObject submenuObject = Object.Instantiate(Manager.menu.uiOptionsMenuPrefab, uiMenu.transform.parent);
            submenuObject.SetActive(false);
            submenuObject.name = registration.TitleEnglish + " Options";
            RadicalMenu submenu = submenuObject.GetComponent<RadicalMenu>();
            registration.Submenu = submenu;
            Transform scroll = submenuObject.transform.Find("Options/Scroll");
            submenu.menuOptions.Clear();
            for (int i = scroll.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(scroll.GetChild(i).gameObject);
            }

            foreach (ModMenuOption definition in registration.Options)
            {
                ModMenuValueOption option = Copy<ModMenuValueOption>(template, scroll, "Option " + definition.English);
                option.Definition = definition;
                option.isOnOffToggle = definition.IsToggle;
                Add(submenu, option);
            }

            ModMenuSubmenuOption entry = Copy<ModMenuSubmenuOption>(template, uiScroll, registration.TitleEnglish);
            entry.Target = submenu;
            entry.TitleEnglish = registration.TitleEnglish;
            entry.TitlePortuguese = registration.TitlePortuguese;
            entry.isOnOffToggle = false;
            Add(uiMenu, entry);

            Debug.Log($"[ModOptionsMenu] '{registration.Title}' added to '{uiMenu.name}' with {registration.Options.Length} options.");
        }

        // A copy of the template with its game script replaced by T, keeping its serialized fields.
        private static T Copy<T>(RadicalMenuOption template, Transform parent, string name) where T : RadicalMenuOption
        {
            GameObject copy = Object.Instantiate(template.gameObject, parent);
            copy.SetActive(false); // no Awake/Start until the fields are in place
            copy.name = name;
            RadicalMenuOption original = copy.GetComponent<RadicalMenuOption>();
            string fields = JsonUtility.ToJson(original);
            Object.DestroyImmediate(original);
            T option = copy.AddComponent<T>();
            JsonUtility.FromJsonOverwrite(fields, option);
            return option;
        }

        private static void Add(RadicalMenu menu, RadicalMenuOption option)
        {
            option.SetParentMenu(menu);
            menu.menuOptions.Add(option);
            option.gameObject.SetActive(true);
        }

        // The game's own "Show damage numbers" option (copies of it lose that script).
        private static RadicalMenuOption FindTemplate(RadicalMenu menu)
        {
            return menu.GetComponentInChildren<RadicalOptionsMenuOption_ShowDamageNumbers>(true);
        }

        public static void SetText(PugText text, string value, bool localize = false)
        {
            if (text == null)
            {
                return;
            }
            text.localize = localize;
            text.Render(value, false, false, true);
        }

        public static void SetTitle(RadicalMenu menu, string title)
        {
            foreach (string path in new[] { "Title/Title bigtext", "Title/Title bigtext shadow" })
            {
                Transform transform = menu.transform.Find(path);
                if (transform != null)
                {
                    SetText(transform.GetComponent<PugText>(), title);
                }
            }
        }
    }

    // One option of a mod's submenu: on/off, or a list of values. Same behaviour as the game's own
    // options (RadicalOptionsMenuOption_ShowDamageNumbers): activate or right goes forward, left back.
    public class ModMenuValueOption : RadicalMenuOption
    {
        [System.NonSerialized] public ModMenuOption Definition;

        private void Start()
        {
            Refresh();
        }

        public override void OnParentMenuActivation()
        {
            base.OnParentMenuActivation();
            Refresh(); // also picks up a language change or an edited config file
        }

        public override bool IsOn()
        {
            return Definition == null || !Definition.IsToggle || Definition.GetBool();
        }

        public override void OnActivated()
        {
            base.OnActivated();
            Step(1);
        }

        public override bool OnSkimRight()
        {
            if (Definition != null && (Definition.IsButton || Definition.IsBinding))
            {
                return false;
            }
            Step(1);
            return true;
        }

        public override bool OnSkimLeft()
        {
            if (Definition != null && (Definition.IsButton || Definition.IsBinding))
            {
                return false;
            }
            Step(-1);
            return true;
        }

        private void Step(int direction)
        {
            if (Definition == null)
            {
                return;
            }
            if (Definition.IsBinding)
            {
                ModOptionsMenu.BeginCapture(Definition);
                Refresh();
                return;
            }
            if (Definition.IsButton)
            {
                Definition.OnPress();
                ModOptionsMenu.RefreshOptions();
                return;
            }
            if (Definition.IsToggle)
            {
                Definition.SetBool(!Definition.GetBool());
            }
            else
            {
                int count = Definition.Values.Length;
                int index = (Definition.CurrentIndex() + direction + count) % count;
                Definition.SetValue(Definition.Values[index]);
            }
            Refresh();
        }

        public void Refresh()
        {
            if (Definition == null)
            {
                return;
            }
            ModOptionsMenu.SetText(labelText, Definition.Label);
            if (Definition.IsButton)
            {
                if (valueText != null)
                {
                    valueText.gameObject.SetActive(false); // a button has no value to show
                }
            }
            else if (Definition.IsBinding)
            {
                ModOptionsMenu.SetText(valueText, ModOptionsMenu.BindingText(Definition));
            }
            else if (Definition.IsToggle)
            {
                ModOptionsMenu.SetText(valueText, Definition.GetBool() ? "on" : "off", true); // game's own text
            }
            else
            {
                ModOptionsMenu.SetText(valueText, Definition.ValueText());
            }
        }
    }

    // A mod's entry in Options > Interface: opens its submenu.
    public class ModMenuSubmenuOption : RadicalMenuOption
    {
        [System.NonSerialized] public RadicalMenu Target;
        [System.NonSerialized] public string TitleEnglish;
        [System.NonSerialized] public string TitlePortuguese;

        private string Title => ModOptionsMenu.Text(TitleEnglish, TitlePortuguese);

        private void Start()
        {
            Refresh();
        }

        public override void OnParentMenuActivation()
        {
            base.OnParentMenuActivation();
            Refresh();
        }

        public override void OnActivated()
        {
            base.OnActivated();
            if (Target != null)
            {
                ModOptionsMenu.SetTitle(Target, Title);
                Manager.menu.PushMenu(Target);
            }
        }

        private void Refresh()
        {
            ModOptionsMenu.SetText(labelText, Title);
            ModOptionsMenu.SetText(valueText, ">");
        }
    }
}
