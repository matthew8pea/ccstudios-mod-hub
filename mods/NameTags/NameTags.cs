using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

// ==========================================================
//  NAME TAGS
//  Humans you spawn get a name floating above their head.
//  Right-click a human: Change name, death notices on/off,
//  tags always visible / only in detail view.
// ==========================================================

namespace CousinNameTags
{
    public class Mod
    {
        public static void Main()
        {
            ModAPI.Register<NameTagsManager>();
        }
    }

    public class NameTagsConfig
    {
        public bool DetailedViewOnly = false;
    }

    // Draws from a shuffled bag: every entry is used once before any repeats.
    public class StringBag
    {
        private readonly List<string> items;
        private readonly Queue<string> bag = new Queue<string>();

        public StringBag(string[] strings)
        {
            items = new List<string>(strings);
        }

        public string Take()
        {
            if (bag.Count == 0) Refill();
            return bag.Dequeue();
        }

        private void Refill()
        {
            for (int i = items.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                string tmp = items[i];
                items[i] = items[j];
                items[j] = tmp;
            }
            for (int i = 0; i < items.Count; i++) bag.Enqueue(items[i]);
        }
    }

    // Names and death messages are from localinterloper's "Name Tags".
    public static class Names
    {
        public static readonly StringBag Human = new StringBag(new string[] {
            "Bob",
            "Bill",
            "Elon",
            "Donald",
            "Fred",
            "Felix",
            "Jack",
            "John",
            "Ivan",
            "Vladimir",
            "Andre",
            "Mario",
            "Alex",
            "Parker",
            "Angela",
            "Jeremie",
            "Stephano",
            "Richard",
            "Joseph",
            "Jensen",
            "Kim",
            "Harrier",
            "Ernest",
            "Isaac",
            "Mike",
            "Jordan",
            "Juan",
            "Jonah",
            "Mitchell",
            "James",
            "Theo",
            "Gabriel",
            "Tony",
            "Garry",
            "Larry",
            "Hans",
            "Sam",
            "Jake",
            "Dave",
            "Richie",
            "Ashley",
            "Sarah",
            "Daniel",
            "Destiny",
            "Samuel",
            "Bryn",
            "Kathrin",
            "Sammy",
            "Singalapoo",
            "Andrew",
            "Jackson",
            "Chase",
            "Brady",
            "Brayden",
            "Zander",
            "Bronson" });
        public static readonly StringBag Android = new StringBag(new string[] {
            "Connor 64",
            "T-801",
            "Wall-D",
            "C4P0",
            "Mark",
            "F4P7R4P" });
    }

    public class NameTagsManager : MonoBehaviour
    {
        public static NameTagsManager Instance;
        public static event System.Action ConfigChanged;
        public NameTagsConfig Config = new NameTagsConfig();

        private const string ConfigFile = "local-interloper-name-tags-config.json";

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            LoadConfig();
            ModAPI.OnItemSpawned += OnItemSpawn;
            ModAPI.OnDeath += OnDeath;
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            ModAPI.OnItemSpawned -= OnItemSpawn;
            ModAPI.OnDeath -= OnDeath;
        }

        private void LoadConfig()
        {
            try
            {
                string path = ConfigFile;
                NameTagsConfig loaded = ModAPI.DeserialiseJSON<NameTagsConfig>(ref path);
                if (loaded != null) Config = loaded;
            }
            catch (System.Exception)
            {
                Config = new NameTagsConfig();
                SaveConfig();
            }
        }

        public void SaveConfig()
        {
            try
            {
                object obj = Config;
                string path = ConfigFile;
                ModAPI.SerialiseJSON(ref obj, ref path);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[NameTags] couldn't save config: " + e.Message);
            }
        }

        public void ToggleDetailedViewOnly()
        {
            Config.DetailedViewOnly = !Config.DetailedViewOnly;
            SaveConfig();
            LoadConfig();
            if (ConfigChanged != null) ConfigChanged();
        }

        private static void OnDeath(object sender, PersonBehaviour person)
        {
            if (person == null) return;
            NameTag tag = person.GetComponent<NameTag>();
            if (tag != null) tag.AnnounceDeath();
        }

        private static void OnItemSpawn(object sender, UserSpawnEventArgs args)
        {
            if (args.Instance.GetComponentInChildren<NameTag>()) return;
            PersonBehaviour person = args.Instance.GetComponent<PersonBehaviour>();
            if (person == null) return;
            for (int i = 0; i < person.Limbs.Length; i++)
            {
                if (person.Limbs[i].RoughClassification == 0)
                {
                    args.Instance.AddComponent<NameTag>();
                    return;
                }
            }
        }
    }

    public class NameTag : MonoBehaviour
    {
        // How far above the head the name floats.
        private const float Offset = 0.5f;
        private const float FontSize = 3f;

        public int deathCount;
        private System.DateTime lastDeath = System.DateTime.Now;
        private bool deathNoticeOff;
        private string tagName = "";

        private PersonBehaviour person;
        private LimbBehaviour head;
        private GameObject tagObject;
        private TextMeshPro text;
        private bool wired;

        public string Name
        {
            get { return tagName; }
            set
            {
                tagName = value;
                if (text != null) text.text = tagName;
            }
        }

        private void Awake()
        {
            person = GetComponent<PersonBehaviour>();
            if (person == null || person.Limbs == null) return;

            for (int i = 0; i < person.Limbs.Length; i++)
            {
                if (person.Limbs[i] != null && person.Limbs[i].RoughClassification == 0)
                {
                    head = person.Limbs[i];
                    break;
                }
            }
            if (head == null) return;

            tagObject = new GameObject("NameTag");
            text = tagObject.AddComponent<TextMeshPro>();
            text.alignment = TextAlignmentOptions.Center;
            text.fontSize = FontSize;

            SetRandomName();
            AddContextMenu();

            Global.main.LimbStatusToggled += OnLimbStatusToggled;
            NameTagsManager.ConfigChanged += UpdateVisibility;
            wired = true;
            UpdateVisibility();
        }

        private void Update()
        {
            if (head == null || tagObject == null) return;
            if (head.PhysicalBehaviour != null && head.PhysicalBehaviour.isDisintegrated)
            {
                Destroy(tagObject);
                Destroy(this);
                return;
            }
            tagObject.transform.position = head.transform.position + Vector3.up * Offset;
        }

        private void OnDestroy()
        {
            if (wired)
            {
                if (Global.main != null) Global.main.LimbStatusToggled -= OnLimbStatusToggled;
                NameTagsManager.ConfigChanged -= UpdateVisibility;
            }
            if (tagObject != null) Destroy(tagObject);
        }

        private void OnLimbStatusToggled(object sender, bool state)
        {
            UpdateVisibility();
        }

        public void UpdateVisibility()
        {
            if (text == null) return;
            text.enabled = true;
            NameTagsManager mgr = NameTagsManager.Instance;
            if (mgr != null && mgr.Config.DetailedViewOnly && Global.main != null) text.enabled = Global.main.ShowLimbStatus;
        }

        private void SetRandomName()
        {
            bool android = false;
            for (int i = 0; i < person.Limbs.Length; i++)
            {
                if (person.Limbs[i] != null && person.Limbs[i].IsAndroid) { android = true; break; }
            }
            Name = android ? Names.Android.Take() : Names.Human.Take();
        }

        // ------------------------------------------------------------
        //  Right-click menu
        // ------------------------------------------------------------
        private void AddContextMenu()
        {
            PhysicalBehaviour[] parts = GetComponentsInChildren<PhysicalBehaviour>();
            for (int i = 0; i < parts.Length; i++)
            {
                List<ContextMenuButton> list = parts[i].ContextMenuOptions.Buttons;

                list.Add(new ContextMenuButton(
                    MenuVisible,
                    "change-name",
                    () => "<color=orange>Change name</color>",
                    "Change entity's name.",
                    new UnityAction(RenameViaPrompt)));

                list.Add(new ContextMenuButton(
                    MenuVisible,
                    "toggle-disable-death-notice",
                    () => "<color=orange>" + (deathNoticeOff ? "Enable" : "Disable") + " death notices</color>",
                    "Enables/disables death notices for this entity.",
                    new UnityAction(() => deathNoticeOff = !deathNoticeOff)));

                list.Add(new ContextMenuButton(
                    MenuVisible,
                    "toggle-use-detail-view",
                    () => NameTagsManager.Instance.Config.DetailedViewOnly
                        ? "<color=orange>Always show name tags</color>" : "<color=orange>Show name tags in detail view</color>",
                    "Toggles if the nametags should be visible always or only in detail view.",
                    new UnityAction(() => NameTagsManager.Instance.ToggleDetailedViewOnly())));

                list.Add(new ContextMenuButton(
                    MenuVisible,
                    "remove-name-tag",
                    () => "<color=orange>Remove name tag</color>",
                    "Removes the name tag.",
                    new UnityAction(() => Destroy(this))));
            }
        }

        // Only while the tag exists and exactly one object is selected.
        private bool MenuVisible()
        {
            return tagObject != null && SelectionController.Main.SelectedObjects.Count == 1;
        }

        private void RenameViaPrompt()
        {
            DialogBox dialog = DialogBoxManager.TextEntry("Enter a name:", "John Doe", new DialogButton[0]);
            dialog.Buttons = new DialogButton[]
            {
                new DialogButton("OK", true, new UnityAction[]
                {
                    () => Name = dialog.EnteredText
                })
            };
        }

        // ------------------------------------------------------------
        //  Death notices
        // ------------------------------------------------------------
        public void AnnounceDeath()
        {
            if (deathNoticeOff) return;
            // the game can report the same death twice in a row
            if ((System.DateTime.Now - lastDeath).TotalSeconds < 1.0) return;
            lastDeath = System.DateTime.Now;
            deathCount++;

            ModAPI.Notify("<color=red><b>" + GetDeathMessage() + "</b></color>");
        }

        // Checked in this order; the first match wins.
        private string GetDeathMessage()
        {
            int broken = 0, dismembered = 0, bruises = 0, disintegrated = 0;
            float bloodFlow = 0f;
            bool inLava = false;
            for (int i = 0; i < person.Limbs.Length; i++)
            {
                LimbBehaviour limb = person.Limbs[i];
                if (limb == null) continue;
                if (limb.Broken) broken++;
                if (limb.IsDismembered) dismembered++;
                bruises += limb.BruiseCount;
                if (limb.CirculationBehaviour != null) bloodFlow += limb.CirculationBehaviour.BloodFlow;
                if (limb.PhysicalBehaviour != null)
                {
                    if (limb.PhysicalBehaviour.isDisintegrated) disintegrated++;
                    if (limb.PhysicalBehaviour.IsInLava) inLava = true;
                }
            }

            if (deathCount % 10 == 0) return Pick(DeathMessages.MultiDeath, deathCount);
            if (head != null && head.PhysicalBehaviour != null && head.PhysicalBehaviour.isDisintegrated) return Pick(DeathMessages.MindBlown, 0);
            if (head != null && head.IsDismembered) return Pick(DeathMessages.Decapitated, 0);
            if (bloodFlow <= 3f) return Pick(DeathMessages.Blood, 0);
            if (inLava) return Pick(DeathMessages.Lava, 0);
            if (disintegrated >= 5) return Pick(DeathMessages.DisintegratedBodyParts, disintegrated);
            if (person.AverageFireIntensity >= 0.75f) return Pick(DeathMessages.Burned, 0);
            if (dismembered >= 3) return Pick(DeathMessages.Dismembered, dismembered);
            if (bruises >= 15) return Pick(DeathMessages.Pulped, bruises);
            if (broken >= 4) return Pick(DeathMessages.Broken, broken);
            if (person.Braindead) return Pick(DeathMessages.BrainDead, 0);
            if (person.OxygenLevel <= 0.1f) return Pick(DeathMessages.Suffocated, 0);
            return Pick(DeathMessages.Generic, 0);
        }

        private string Pick(StringBag bag, int count)
        {
            return bag.Take().Replace("#name", tagName).Replace("#count", count.ToString());
        }
    }

    public static class DeathMessages
    {
        public static readonly StringBag Generic = new StringBag(new string[] {
            "#name died",
            "#name is no more",
            "#name is dead",
            "#name saw better days",
            "#name left us",
            "#name achieved maximum entropy",
            "#name got wrecked",
            "#name's lights went out" });
        public static readonly StringBag Blood = new StringBag(new string[] {
            "#name had to little blood left",
            "#name was all out of blood",
            "#name ran out of red stuff",
            "#name spilled too much blood",
            "#name was juiced a bit too hard",
            "#name bled out" });
        public static readonly StringBag MindBlown = new StringBag(new string[] {
            "#name had a mind blowing experience",
            "#name's head is no more",
            "#name lost their head",
            "#name had their mind blown",
            "#name became headless",
            "#name had their head blown off" });
        public static readonly StringBag BrainDead = new StringBag(new string[] {
            "#name's noggin is no longer working",
            "#name's brain has gone out of commission",
            "#name's brains became paint",
            "#name's died due to severe head trauma",
            "#name's brain stopped working",
            "#name's grey goop got one too many times",
            "#name's brains were scrambled",
            "#name's brains were all messed up",
            "#name's head saw better days",
            "#name's brain is not in the right place",
            "#name un-learned everything",
            "#name sustained heavy brain injury",
            "#name is brain-dead (more than ever)",
            "#name took one too many hits to the head",
            "#name needs a new brain" });
        public static readonly StringBag MultiDeath = new StringBag(new string[] {
            "#name died #count times" });
        public static readonly StringBag Broken = new StringBag(new string[] {
            "#name had #count broken limbs",
            "#name was broken in #count different places",
            "#count broken limbs might have something to do with the death of #name" });
        public static readonly StringBag DisintegratedBodyParts = new StringBag(new string[] {
            "#name had to little body parts left",
            "#name had #count body parts removed",
            "#name had #count body parts missing",
            "#name lost #count body parts",
            "#name couldn't find #count of their body parts in time",
            "#name was missing a few pieces" });
        public static readonly StringBag Pulped = new StringBag(new string[] {
            "#name got pulped to death",
            "#name was turn into a piñata",
            "#name turned too blue",
            "#name took about #count hits",
            "#name took a good beating" });
        public static readonly StringBag Suffocated = new StringBag(new string[] {
            "#name was deprived of oxygen",
            "#name experienced respiratory problems",
            "#name suffocated",
            "#name died from lack of oxygen" });
        public static readonly StringBag Dismembered = new StringBag(new string[] {
            "#name was missing #count limbs",
            "#name died due to lack of limbs",
            "#name had #count severed limbs",
            "#name was missing too many limbs" });
        public static readonly StringBag Decapitated = new StringBag(new string[] {
            "#name's head could use some glue",
            "#name's head had been cut off",
            "#name no longer has a head",
            "#name was decapitated",
            "#name no longer has a neck",
            "#name is missing a neck" });
        public static readonly StringBag Burned = new StringBag(new string[] {
            "#name's been fried to a crisp",
            "#name burned to death",
            "#name was fried",
            "#name experienced rapid oxidation",
            "#name got rather crispy",
            "#name had a very bad fever" });
        public static readonly StringBag Lava = new StringBag(new string[] {
            "#name tried swimming in lava",
            "#name tried drinking lava",
            "#name spent too much time in lava",
            "#name was consumed by lava",
            "#name got to intimate with lava" });
    }
}
