using System.Text.RegularExpressions;
using DmGame.UI;

namespace DmGame.Game;

public static partial class Adapters
{
    // The engine writes its event texts in English (they are a log). What reaches a notice is said in the player's language.
    static readonly (Regex En, string Es)[] Notices =
    {
        (new(@"^(.+) gains (\d+) XP\.$"), "$1 gana $2 PX."),
        (new(@"^(.+) receives (.+)\.$"), "$1 recibe $2."),
        (new(@"^(.+) gives (.+) to (.+)\.$"), "$1 le da $2 a $3."),
        (new(@"^(.+) pays (.+) to (.+)\.$"), "$1 le paga $2 a $3."),
        (new(@"^(.+) pays (.+)\.$"), "$1 paga $2."),
        (new(@"^(.+) loses (.+)\.$"), "$1 pierde $2."),
        (new(@"^(.+) takes (.+)\.$"), "$1 recoge $2."),
        (new(@"^(.+) spots (.+)\.$"), "$1 descubre $2."),
        (new(@"^(.+) joins the party\.$"), "$1 se une al grupo."),
        (new(@"^(.+) leaves the party\.$"), "$1 deja el grupo."),
    };

    public static string Notice(string text)
    {
        if (Loc.Language != "es") return text;
        foreach (var (en, es) in Notices) if (en.IsMatch(text)) return en.Replace(text, es);
        return text;
    }
}
