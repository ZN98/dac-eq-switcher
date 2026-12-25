using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DacEqSwitcher
{
    /// Adding, editing, moving and deleting rules (all from Home). Rules are checked from the top;
    /// the first that matches picks the EQ.
    static class Rules
    {
        /// Shows the rule editor for a new rule. True if one was added.
        public static bool AddRule(AppCore core, MainForm shell)
        {
            if (core.Fields.Count == 0)
            {
                shell.Error("Connect your DAC once so the app can find out which settings it reports. Then you can add rules.");
                return false;
            }
            var r = new Rule();
            using (var d = new RuleDialog(core, r, false))
                if (d.ShowDialog(shell) != DialogResult.OK) return false;
            core.Settings.Rules.Add(r);
            core.SaveSettings();
            core.Changed();
            return true;
        }

        /// Edits (or deletes) a rule. True if anything changed.
        public static bool EditRule(AppCore core, MainForm shell, Rule rule)
        {
            var copy = new Rule
            {
                Profile = rule.Profile,
                Conditions = rule.Conditions.Select(c => new Condition { Field = c.Field, Value = c.Value }).ToList(),
            };
            using (var d = new RuleDialog(core, copy, true))
            {
                if (d.ShowDialog(shell) != DialogResult.OK) return false;
                int i = core.Settings.Rules.IndexOf(rule);
                if (i < 0) return false;
                if (d.DeleteRequested) core.Settings.Rules.RemoveAt(i);
                else core.Settings.Rules[i] = copy;
            }
            core.SaveSettings();
            core.Changed();
            return true;
        }

        /// Moves a rule up (-1) or down (+1).
        public static void Move(AppCore core, Rule rule, int d)
        {
            var rules = core.Settings.Rules;
            int i = rules.IndexOf(rule), j = i + d;
            if (i < 0 || j < 0 || j >= rules.Count) return;
            rules[i] = rules[j]; rules[j] = rule;
            core.SaveSettings();
            core.Changed();
        }

        public static void Delete(AppCore core, Rule rule)
        {
            if (!core.Settings.Rules.Remove(rule)) return;
            core.SaveSettings();
            core.Changed();
        }
    }
}
