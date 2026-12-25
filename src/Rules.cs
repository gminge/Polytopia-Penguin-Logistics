namespace PenguinLogistics;

internal enum Skill { None, Burst, Volley, Stasis, Overload, Guard }

internal static class Rules
{
    internal static Skill For(string id) => id switch
    {
        "pltexas" => Skill.Burst,
        "plexusiai" => Skill.Overload,
        "pllemuen" => Skill.Volley,
        "plmostima" => Skill.Stasis,
        "plbison" => Skill.Guard,
        _ => Skill.None
    };

    internal static int Period(Skill skill) => skill switch
    {
        Skill.Burst or Skill.Overload or Skill.Guard => 2,
        Skill.Volley or Skill.Stasis => 3,
        _ => 0
    };

    internal static int Remaining(int period, uint turn, ushort created, int recharge)
    {
        if (recharge > 0) return recharge;
        long age = Math.Max(0, (long)turn - created);
        return (int)Math.Max(0, period - age);
    }

    internal static bool InRange(Skill skill, int dx, int dy)
    {
        int x = Math.Abs(dx), y = Math.Abs(dy);
        if (x + y == 0) return false;
        return skill switch
        {
            Skill.Burst => Math.Max(x, y) == 1,
            Skill.Stasis => x + y <= 2,
            Skill.Volley => true,
            _ => false
        };
    }

    // GLD stores tenths of a hit point. Round the bonus to whole displayed HP.
    internal static int BonusHealth(int maxHealth) => ((maxHealth + 99) / 100) * 10;
}
