using UnityEngine;

// ENGINE - nothing to edit in this file.
// To make a human, open one of the Human01.cs ... Human15.cs files.

namespace Mod
{
    public class Mod
    {
        public static void Main()
        {
            Human01.Add();
            Human02.Add();
            Human03.Add();
            Human04.Add();
            Human05.Add();
            Human06.Add();
            Human07.Add();
            Human08.Add();
            Human09.Add();
            Human10.Add();
            Human11.Add();
            Human12.Add();
            Human13.Add();
            Human14.Add();
            Human15.Add();
            HumanHD01.Add();
            HumanHD02.Add();
            HumanHD03.Add();
        }
    }

    public static class HumanAdder
    {
        public static void Add(string name, string description, string folder, bool customBlood, int r, int g, int b)
        {
            Add(name, description, folder, customBlood, r, g, b, 1f);
        }

        // scale: 1 = normal sheets (18x79), 2 = double-res sheets (36x158)
        public static void Add(string name, string description, string folder, bool customBlood, int r, int g, int b, float scale)
        {
            if (string.IsNullOrEmpty(name)) return; // empty name = slot is off

            Texture2D skin = ModAPI.LoadTexture(folder + "/skin.png");
            Texture2D flesh = ModAPI.LoadTexture(folder + "/flesh.png");
            Texture2D bone = ModAPI.LoadTexture(folder + "/bone.png");

            ModAPI.Register(
                new Modification()
                {
                    OriginalItem = ModAPI.FindSpawnable("Human"),
                    NameOverride = name,
                    DescriptionOverride = description,
                    CategoryOverride = ModAPI.FindCategory("Entities"),
                    AfterSpawn = (Instance) =>
                    {
                        PersonBehaviour person = Instance.GetComponent<PersonBehaviour>();
                        person.SetBodyTextures(skin, flesh, bone, scale);

                        if (customBlood)
                        {
                            person.SetBloodColour((byte)r, (byte)g, (byte)b);
                        }
                    }
                }
            );
        }
    }
}
