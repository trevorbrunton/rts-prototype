using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

namespace RTS
{
    /// <summary>Which profile lines ApplyToProfile takes: ai.* and seatN.* (Shared), slotN.* (Slot) or all, in file order.</summary>
    public enum TuningScope { All, Shared, Slot }

    /// <summary>
    /// Balance and AI tweaks given at run time (-rts-tuning FILE), so a tuning round can try many changes on one build.
    /// One override per line, "key = value" to set or "key *= factor" to scale; '#' starts a comment. Keys:
    ///   faction.field                  a faction number, e.g. drift.salvageShare
    ///   faction.unit.field             a unit or structure number, e.g. drift.deckhand.hp, compact.redoubt.range
    ///   faction.unit.ability.field     a unit's ability number, e.g. seamkin.purl.ability.cooldown
    ///   ai.easy|normal|hard|all.field  a computer player's profile (AIProfile), e.g. ai.normal.attackPowerRatio
    ///   slot0.field, slot1.field       one self-play seat only, applied last, after the sampled opening and
    ///                                  personality, so it plays as written (exploit builds)
    ///   seat0.field, seat1.field       one seat only, in the shared position with ai.* (AI tweaks screened head to head,
    ///                                  tested exactly as they would be accepted)
    ///   rival0.field, rival1.field     that seat's rival commander (RivalDef), e.g. rival0.holdBar, rival1.greed; a curve's
    ///   rival0.curve.part              ends as rival0.edge.from|to|steep. Changes a copy, so the same rival can play itself
    ///                                  with different numbers (league search, tools/tune league). Needs -rts-rivalN.
    ///   objective.field                a skirmish objective rule (SeamSurgeRules), e.g. objective.seamSurge = 1 turns the
    ///                                  Seam Surge node on, objective.gapOre its comeback share
    /// Only numbers and switches (0/1) can be changed. Unknown keys are refused, never ignored.
    /// Accepted tweaks are written back into Defs.cs and AIProfile.cs by hand; this is for trying them.
    /// </summary>
    public static class TuningOverrides
    {
        public struct Override
        {
            public string key;
            public bool scale;
            public float value;
            public override string ToString() => key + (scale ? " *= " : " = ") + value.ToString("0.####", CultureInfo.InvariantCulture);
        }

        public static List<Override> Parse(string text)
        {
            var list = new List<Override>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw;
                int hash = line.IndexOf('#');
                if (hash >= 0) line = line.Substring(0, hash);
                line = line.Trim();
                if (line.Length == 0) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) throw new System.FormatException("tuning line needs 'key = value' or 'key *= factor': " + raw.Trim());
                bool scale = line[eq - 1] == '*';
                string key = line.Substring(0, scale ? eq - 1 : eq).Trim();
                string val = line.Substring(eq + 1).Trim();
                if (!float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || float.IsNaN(v) || float.IsInfinity(v))
                    throw new System.FormatException("tuning value is not a finite number: " + raw.Trim());
                list.Add(new Override { key = key, scale = scale, value = v });
            }
            return list;
        }

        static bool IsRivalKey(string key) => key.StartsWith("rival0.") || key.StartsWith("rival1.");

        static bool IsProfileKey(string key) => key.StartsWith("ai.") || key.StartsWith("slot0.") || key.StartsWith("slot1.") || key.StartsWith("seat0.") || key.StartsWith("seat1.");

        /// <summary>Changes the shared faction definitions. Profile keys are left for ApplyToProfile.</summary>
        public static DefUndo ApplyToDefs(List<Override> list)
        {
            var undo = new DefUndo();
            try
            {
                foreach (var o in list)
                {
                    if (IsProfileKey(o.key) || IsRivalKey(o.key)) continue;
                    var (target, field) = ResolveDef(o.key);
                    Set(target, field, o, undo);
                }
            }
            catch { undo.Restore(); throw; }
            return undo;
        }

        /// <summary>Changes one computer player's profile: ai.&lt;its difficulty&gt;, ai.all and slot&lt;n&gt; keys, in file order.</summary>
        public static void ApplyToProfile(AIProfile p, int slot, List<Override> list, TuningScope scope = TuningScope.All)
        {
            string diff = "ai." + p.difficulty.ToString().ToLowerInvariant() + ".", slotKey = "slot" + slot + ".", seatKey = "seat" + slot + ".";
            foreach (var o in list)
            {
                bool shared = scope != TuningScope.Slot, slotted = scope != TuningScope.Shared;
                string field = shared && o.key.StartsWith(diff) ? o.key.Substring(diff.Length)
                             : shared && o.key.StartsWith("ai.all.") ? o.key.Substring(7)
                             : shared && o.key.StartsWith(seatKey) ? o.key.Substring(seatKey.Length)
                             : slotted && o.key.StartsWith(slotKey) ? o.key.Substring(slotKey.Length) : null;
                if (field == null) continue;
                Set(p, ProfileField(field, o.key), o, null);
            }
        }

        /// <summary>Throws ArgumentException for any key that names nothing, without changing anything.</summary>
        public static void Validate(List<Override> list)
        {
            foreach (var o in list)
            {
                if (IsProfileKey(o.key))
                {
                    var parts = o.key.Split('.');
                    if (parts[0] == "ai" && (parts.Length != 3 || System.Array.IndexOf(new[] { "easy", "normal", "hard", "all" }, parts[1]) < 0))
                        throw new System.ArgumentException("tuning key " + o.key + ": use ai.easy|normal|hard|all.<field>");
                    if (parts[0] != "ai" && parts.Length != 2) throw new System.ArgumentException("tuning key " + o.key + ": use slot0|slot1|seat0|seat1.<field>");
                    CheckType(ProfileField(parts[parts.Length - 1], o.key), o);
                }
                else if (IsRivalKey(o.key)) SetRival(new RivalDef(), o.key.Substring(7), o);   // a throwaway: checks the path and type
                else
                {
                    var (_, field) = ResolveDef(o.key);
                    CheckType(field, o);
                }
            }
        }

        /// <summary>
        /// One seat's rival with its rival&lt;slot&gt;.* lines applied, in file order, to a copy (the shared rival is never
        /// changed). No lines: the rival itself. Lines for a seat that plays the classic AI are refused.
        /// </summary>
        public static RivalDef ApplyToRival(RivalDef r, int slot, List<Override> list)
        {
            string prefix = "rival" + slot + ".";
            RivalDef copy = null;
            foreach (var o in list)
            {
                if (!o.key.StartsWith(prefix)) continue;
                if (r == null) throw new System.ArgumentException("tuning key " + o.key + ": slot " + slot + " plays the classic AI (give it a rival with -rts-rival" + slot + ")");
                copy = copy ?? r.Clone();
                SetRival(copy, o.key.Substring(prefix.Length), o);
            }
            return copy ?? r;
        }

        static void SetRival(RivalDef r, string path, Override o)
        {
            var parts = path.Split('.');
            var fi = typeof(RivalDef).GetField(parts[0], BindingFlags.Public | BindingFlags.Instance);
            if (parts.Length == 1 && fi != null && Tunable(fi)) { Set(r, fi, o, null); return; }
            if (parts.Length == 2 && fi != null && fi.FieldType == typeof(UtilityCurve))
            {
                var part = typeof(UtilityCurve).GetField(parts[1], BindingFlags.Public | BindingFlags.Instance);
                if (part != null && Tunable(part))
                {
                    object curve = fi.GetValue(r);   // boxed copy: change it, then put it back
                    Set(curve, part, o, null);
                    fi.SetValue(r, curve);
                    return;
                }
            }
            throw new System.ArgumentException("tuning key " + o.key + ": a rival has no number '" + path + "' (a field such as holdBar, or edge|size|boredom.from|to|steep)");
        }

        static FieldInfo ProfileField(string name, string key)
        {
            var fi = typeof(AIProfile).GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (fi == null || !Tunable(fi) || name == "difficulty") throw new System.ArgumentException("tuning key " + key + ": AIProfile has no number or switch '" + name + "'");
            return fi;
        }

        static (object, FieldInfo) ResolveDef(string key)
        {
            var parts = key.Split('.');
            if (parts[0] == "objective")
            {
                if (parts.Length != 2) throw new System.ArgumentException("tuning key " + key + ": use objective.<field>");
                var of = typeof(SeamSurgeRules).GetField(parts[1], BindingFlags.Public | BindingFlags.Instance);
                if (of == null || !Tunable(of)) throw new System.ArgumentException("tuning key " + key + ": the objective rules have no number or switch '" + parts[1] + "'");
                return (SeamSurgeRules.Current, of);
            }
            var f = parts.Length >= 2 ? Factions.ById(parts[0]) : null;
            if (f == null) throw new System.ArgumentException("tuning key " + key + ": no faction '" + parts[0] + "' (compact, drift, seamkin; or objective)");
            object target;
            string name;
            if (parts.Length == 2) { target = f; name = parts[1]; }
            else
            {
                if (f.units.TryGetValue(parts[1], out var u)) target = u;
                else if (f.buildings.TryGetValue(parts[1], out var b)) target = b;
                else throw new System.ArgumentException("tuning key " + key + ": " + f.id + " has no unit or structure '" + parts[1] + "'");
                if (parts.Length == 4 && parts[2] == "ability" && target is UnitDef ud && ud.ability != null) { target = ud.ability; name = parts[3]; }
                else if (parts.Length == 3) name = parts[2];
                else throw new System.ArgumentException("tuning key " + key + ": too many parts");
            }
            var fi = target.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (fi == null || !Tunable(fi)) throw new System.ArgumentException("tuning key " + key + ": no number or switch '" + name + "'");
            return (target, fi);
        }

        static bool Tunable(FieldInfo fi) => !fi.IsInitOnly && (fi.FieldType == typeof(float) || fi.FieldType == typeof(int) || fi.FieldType == typeof(bool));

        static void CheckType(FieldInfo fi, Override o)
        {
            if (fi.FieldType == typeof(bool) && (o.scale || o.value != 0f && o.value != 1f))
                throw new System.ArgumentException("tuning key " + o.key + " is a switch: set it to 0 or 1");
        }

        static void Set(object target, FieldInfo fi, Override o, DefUndo undo)
        {
            CheckType(fi, o);
            var old = fi.GetValue(target);
            object now;
            if (fi.FieldType == typeof(float)) now = o.scale ? (float)old * o.value : o.value;
            else if (fi.FieldType == typeof(int)) now = (int)System.Math.Round(o.scale ? (int)old * o.value : o.value, System.MidpointRounding.AwayFromZero);
            else now = o.value != 0f;
            fi.SetValue(target, now);
            undo?.Add(() => fi.SetValue(target, old));
        }

        /// <summary>Every tunable key with its current value and type ("key=value  # float|int|bool", bools as 0/1), for tools/tune.</summary>
        public static List<string> Catalog()
        {
            var lines = new List<string>();
            foreach (var f in Factions.All)
            {
                AddFields(lines, f.id, f);
                foreach (var id in SortedKeys(f.units))
                {
                    var u = f.units[id];
                    AddFields(lines, f.id + "." + id, u);
                    if (u.ability != null) AddFields(lines, f.id + "." + id + ".ability", u.ability);
                }
                foreach (var id in SortedKeys(f.buildings)) AddFields(lines, f.id + "." + id, f.buildings[id]);
            }
            AddFields(lines, "objective", SeamSurgeRules.Current);
            foreach (var d in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
                AddFields(lines, "ai." + d.ToString().ToLowerInvariant(), AIProfile.For(d), "difficulty");
            return lines;
        }

        /// <summary>Every rival's tunable numbers ("rival.&lt;id&gt;.holdBar=0.35  # float", curves as rival.&lt;id&gt;.edge.from),
        /// for tools/tune league (steep only for logistic curves). Set them with rival0.* / rival1.* keys.</summary>
        public static List<string> RivalCatalog()
        {
            var lines = new List<string>();
            foreach (var r in Rivals.All)
            {
                AddFields(lines, "rival." + r.id, r);
                foreach (var fi in typeof(RivalDef).GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (fi.FieldType != typeof(UtilityCurve)) continue;
                    var c = (UtilityCurve)fi.GetValue(r);
                    // only a logistic curve uses steep: listing it for the others would give a search a number that does nothing
                    AddFields(lines, "rival." + r.id + "." + fi.Name, c, c.shape == CurveShape.Logistic ? null : "steep");
                }
            }
            return lines;
        }

        static List<string> SortedKeys<T>(Dictionary<string, T> d)
        {
            var k = new List<string>(d.Keys);
            k.Sort(System.StringComparer.Ordinal);
            return k;
        }

        static void AddFields(List<string> lines, string prefix, object o, string skip = null)
        {
            foreach (var fi in o.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!Tunable(fi) || fi.Name == skip) continue;
                var v = fi.GetValue(o);
                string s = v is bool b ? (b ? "1" : "0") : v is float fl ? fl.ToString("0.0###", CultureInfo.InvariantCulture) : v.ToString();
                string type = v is bool ? "bool" : v is float ? "float" : "int";
                lines.Add(prefix + "." + fi.Name + "=" + s + "  # " + type);
            }
        }
    }
}
