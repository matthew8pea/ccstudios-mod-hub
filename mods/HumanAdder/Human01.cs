// ===========================================================
//  HUMAN 01
//
//  1. Type a name between the quotes on the "name" line.
//     (Leave it empty and this human is OFF.)
//  2. Edit the picture files in  humans/human01  to change the look.
//     skin.png = outside, flesh.png = gore, bone.png = skeleton.
//  3. Save, then reload mods in the game.
// ===========================================================

namespace Mod
{
    public static class Human01
    {
        public static void Add()
        {
            string name        = "Green Human";
            string description = "Example custom human.";

            // Optional custom blood colour. Change false to true to use it.
            // Numbers are 0 to 255 (red, green, blue).
            bool customBlood = true;
            int red   = 40;
            int green = 200;
            int blue  = 40;

            // ---- don't edit below this line ----
            HumanAdder.Add(name, description, "humans/human01", customBlood, red, green, blue);
        }
    }
}
