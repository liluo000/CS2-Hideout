namespace HideoutShared
{
    // The desktop and the game use this same closed vocabulary. No user-provided
    // console command, team name or weapon string crosses the session channel.
    internal static class RoomActions
    {
        static readonly string[] weapons = (
            "elite p250 fiveseven deagle cz75a revolver bizon p90 mp5sd mp9 mp7 mac10 ump45 " +
            "mag7 sawedoff nova xm1014 famas galilar m4a1 m4a1_silencer ak47 aug sg556 ssg08 awp scar20 g3sg1 negev m249"
        ).Split(' ');

        public static bool RelativeRoster(string id)
        {
            return id=="allyadd" || id=="allysub" || id=="enemyadd" || id=="enemysub";
        }
        public static bool Roster(string id)
        {
            return RelativeRoster(id) || id=="ctadd" || id=="ctsub" || id=="tadd" || id=="tsub" || id=="restart" || id=="clear";
        }
        public static bool Scouts(string id) { return id=="scoutson" || id=="scoutsoff"; }
        public static bool Known(string id) { return Roster(id) || Scouts(id) || ConsoleText(id)!=""; }
        public static bool Allowed(string id,int mode,int side)
        {
            if (!Known(id)) return false;
            if (RelativeRoster(id)) return mode==0;
            if (id.StartsWith("gun", System.StringComparison.Ordinal)) return mode<=1;
            if (Scouts(id)) return mode==0;
            if (mode==0) return true;
            return side==0 ? id!="ctadd" && id!="ctsub" : id!="tadd" && id!="tsub";
        }
        public static string ConsoleText(string id)
        {
            switch (id)
            {
                case "ctadd": return "bot_add_ct";
                case "tadd": return "bot_add_t";
                case "restart": return "mp_restartgame 1";
                case "style0": return "css_damage_style auto";
                case "style1": return "css_damage_style classic";
                case "style2": return "css_damage_style pw";
                case "reroll": return "br_reroll";
                case "ffon": return "mp_friendlyfire 1";
                case "ffoff": return "mp_friendlyfire 0";
                case "bhopon": return "sv_enablebunnyhopping 1;sv_autobunnyhopping 1";
                case "bhopoff": return "sv_autobunnyhopping 0;sv_enablebunnyhopping 0";
                case "knifeon": return "mp_drop_knife_enable 1";
                case "knifeoff": return "mp_drop_knife_enable 0";
                case "showbots": return "bh_identity_mode bot";
                case "showplayers": return "bh_identity_mode player";
                case "freeze0": return "mp_freezetime 0";
                case "freeze4": return "mp_freezetime 4";
                case "gunauto": return "bot_loadout \"\"";
            }
            string name=Weapon(id);
            if (name=="") return "";
            bool pistol=id[3]=='0' && id[4]<'6';
            return "bot_loadout "+name+(pistol ? "" : " tec9")+" vesthelm defuser";
        }
        public static string Weapon(string id)
        {
            if (id==null || id.Length!=5 || !id.StartsWith("gun",System.StringComparison.Ordinal) ||
                id[3]<'0' || id[3]>'2' || id[4]<'0' || id[4]>'9') return "";
            int i=(id[3]-'0')*10 + id[4]-'0';
            return weapons[i];
        }

        // Keep the first 208 bits random. A fixed-length tail lets the server
        // bootstrap from the selected map before the first desktop poll.
        public static string Seed(string key,string plan,bool rotate)
        {
            return key.Substring(0,52)+"4b41"+plan+(rotate ? "1" : "0");
        }
        public static string InitialCode(string key)
        {
            return key.Length==64 && key.Substring(52,4)=="4b41" && (key[63]=='0' || key[63]=='1')
                ? key.Substring(56,7) : "";
        }
    }
}
