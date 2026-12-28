using Dm.Core.Common;
using Dm.Core.Rules.Data;

namespace Dm.Core.Rules.Data
{
    public sealed partial class Rulepack
    {
        /// <summary>
        /// Creates a creature from a monster template. HP are the stat block average, or rolled from the hit dice
        /// when <paramref name="hpRng"/> is given. The creature starts Hostile and AI-controlled.
        /// </summary>
        public Creature SpawnMonster(string templateId, string id, string? name = null, Rng? hpRng = null)
        {
            var m = Monster(templateId);
            int hp = hpRng is null ? m.Hp : Math.Max(1, DiceExpr.Parse(m.HpDice).Roll(hpRng).Total);
            double cr = MonsterDef.CrValue(m.Cr);
            var c = new Creature
            {
                Id = id, Name = name ?? m.Name, Kind = CreatureKind.Monster, TemplateId = m.Id,
                Level = Math.Max(1, (int)Math.Floor(cr)), Cr = m.Cr, XpValue = m.Xp > 0 ? m.Xp : XpForCr(m.Cr),
                Size = m.Size, CreatureType = m.Type, Tags = m.Tags.ToList(),
                Abilities = m.Abilities.Clone(), ProficiencyBonus = m.Pb,
                SkillBonusOverrides = new Dictionary<string, int>(m.Skills),
                SaveBonusOverrides = new Dictionary<string, int>(m.Saves),
                InitiativeBonusOverride = m.Initiative, FixedAc = m.Ac, PassivePerceptionOverride = m.PassivePerception,
                Hp = hp, MaxHp = hp, Speed = m.Speed, Speeds = new Dictionary<string, int>(m.Speeds), Senses = new Dictionary<string, int>(m.Senses),
                Resistances = m.Resistances.ToList(), Immunities = m.Immunities.ToList(), Vulnerabilities = m.Vulnerabilities.ToList(),
                ConditionImmunities = m.ConditionImmunities.ToList(), Languages = m.Languages.ToList(),
                Features = m.Traits.Select(t => t.Id).ToList(),
                Actions = Json.Clone(m.Actions), BonusActions = Json.Clone(m.BonusActions), Reactions = Json.Clone(m.Reactions),
                Attitude = Attitude.Hostile, HitDie = DiceExpr.Parse(m.HpDice).Sides,
            };
            c.WeaponTraining.AddRange(new[] { "simple", "martial" });
            c.ArmorTraining.AddRange(new[] { "light", "medium", "heavy", "shield" });
            foreach (var g in m.Gear) c.AddItem(g, 1);
            foreach (var a in c.Actions.Concat(c.BonusActions))
            {
                if (a.Recharge is int min)
                    c.Resources["action:" + a.Id] = new ResourcePool { Current = 1, Max = 1, Recharge = "recharge", RechargeMin = min };
                else if (a.UsesPerDay is int uses)
                    c.Resources["action:" + a.Id] = new ResourcePool { Current = uses, Max = uses, Recharge = "long_rest" };
            }
            if (m.Spellcasting is { } sc)
            {
                c.SpellcastingAbility = sc.Ability;
                if (sc.SaveDc > 0) c.SpellSaveDcOverride = sc.SaveDc;
                if (sc.AttackBonus != 0) c.SpellAttackOverride = sc.AttackBonus;
                foreach (var s in sc.AtWill)
                {
                    if (Spells.TryGetValue(s, out var def) && def.Level == 0) c.Cantrips.Add(s);
                    else c.FreeSpells[s] = "";
                }
                foreach (var (s, uses) in sc.PerDay)
                {
                    c.FreeSpells[s] = "spell:" + s;
                    c.Resources["spell:" + s] = new ResourcePool { Current = uses, Max = uses, Recharge = "long_rest" };
                }
            }
            return c;
        }
    }
}
