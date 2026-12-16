// Kinds.cs - product-family bookkeeping that is pure enough to unit-test offline.
//
// Deliberately free of COM, System.Management and System.Diagnostics.Process: every member here
// works on plain strings and JMap lists, so tests\coreself\KindsTests.cs covers the
// ZWCAD/AutoCAD/GstarCAD rules (alias normalization, process-name matching, "which family is
// running", "does this open document match") without a CAD installed or running.
//
// Cad.cs keeps thin wrappers (Families / IsAnyKind / NormalizeKind / ResolveAnyKind) so the
// existing call sites do not change, and Procs.cs / Commands.cs go through the same rules.
// Adding a family is: append it to Families below plus its
// KnownProducts/UnversionedProgId/ClassifyProcess branches (all in Cad.cs).

using System;
using System.Collections.Generic;
using System.IO;

namespace CadHelper
{
    internal static class Kinds
    {
        /// <summary>Every product family this tool can drive. "gstarcad" is GstarCAD (浩辰CAD),
        /// whose executable is gcad.exe - NOT gstarcad.exe; that is what the process needle is.</summary>
        internal static readonly string[] Families = new string[] { "zwcad", "autocad", "gstarcad" };

        internal const string Any = "any";
        internal const string Zwcad = "zwcad";
        internal const string AutoCad = "autocad";
        internal const string GstarCad = "gstarcad";

        // GstarCAD's Chinese names, written as escapes on purpose: this file is compiled with
        // -codepage:65001 and must stay identical whatever the console code page is.
        private const string CjkGstar = "\u6d69\u8fb0";        // 浩辰
        private const string CjkGstarCad = "\u6d69\u8fb0cad";  // 浩辰cad

        /// <summary>Canonical family name for a user-typed -App value: "gcad", "浩辰", "GStarCAD"
        /// all mean gstarcad; "acad" means autocad; "*"/"auto"/empty mean any. Anything else is
        /// returned trimmed and lowercased so the caller can report it as-is.</summary>
        internal static string Normalize(string kind)
        {
            string k = kind == null ? "" : kind.Trim().ToLowerInvariant();
            if (k.Length == 0) return Any;
            if (k == "*" || k == "auto" || k == Any) return Any;
            if (k == GstarCad || k == "gcad" || k == CjkGstar || k == CjkGstarCad) return GstarCad;
            if (k == "acad") return AutoCad;
            return k;
        }

        /// <summary>True for "any" (the default: resolve from the running instances).</summary>
        internal static bool IsAny(string kind)
        {
            return string.Equals(Normalize(kind), Any, StringComparison.Ordinal);
        }

        /// <summary>The canonical family, or null when the value is not one of Families
        /// ("any" and unknown strings both give null).</summary>
        internal static string FamilyOf(string kind)
        {
            string k = Normalize(kind);
            for (int i = 0; i < Families.Length; i++)
                if (string.Equals(Families[i], k, StringComparison.Ordinal)) return Families[i];
            return null;
        }

        /// <summary>Substring that identifies a family's processes: acad.exe / gcad.exe /
        /// zwcad.exe. null for "any" (and for anything that is not a family).</summary>
        internal static string ProcessNeedle(string family)
        {
            string f = FamilyOf(family);
            if (f == null) return null;
            if (f == AutoCad) return "acad";
            if (f == GstarCad) return "gcad";
            return "zwcad";
        }

        /// <summary>Does this process name (or a full command line) belong to the requested
        /// kind? "any" matches every family, case-insensitively. Note gcad does NOT contain
        /// "acad", which is why GstarCAD needs its own needle instead of reusing AutoCAD's.</summary>
        internal static bool ProcessMatches(string processName, string kind)
        {
            if (string.IsNullOrEmpty(processName)) return false;
            if (IsAny(kind))
            {
                return processName.IndexOf("acad", StringComparison.OrdinalIgnoreCase) >= 0
                    || processName.IndexOf("gcad", StringComparison.OrdinalIgnoreCase) >= 0
                    || processName.IndexOf("zwcad", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            string needle = ProcessNeedle(kind);
            if (needle == null) return false;
            return processName.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Pick the family a request should drive, without touching COM: the family that
        /// already owns the target document wins; otherwise exactly one running family wins;
        /// two or more running families are AMBIGUOUS_PRODUCT and none is NO_INSTANCE.
        /// <paramref name="running"/> entries carry "kind" (and optionally "product"/"pid").</summary>
        internal static string PickKindFor(List<JMap> running, JMap owner, out string errorCode)
        {
            errorCode = null;
            if (owner != null)
            {
                string ownerKind = owner.Str("kind", null);
                if (!string.IsNullOrEmpty(ownerKind)) return Normalize(ownerKind);
            }
            bool[] present = PresentFamilies(running);
            string only = null;
            int count = 0;
            for (int i = 0; i < Families.Length; i++)
            {
                if (!present[i]) continue;
                count++;
                if (count == 1) only = Families[i];
            }
            if (count == 0) { errorCode = "NO_INSTANCE"; return null; }
            if (count == 1) return only;
            errorCode = "AMBIGUOUS_PRODUCT";
            return null;
        }

        /// <summary>The bucket-and-decide half of -App any: <paramref name="detail"/> always carries one
        /// array per family (product/pid/title per instance, empty when that family is absent), and
        /// the return value is PickKindFor's answer. Never launches or attaches to anything.</summary>
        internal static string ResolveAnyKindFrom(List<JMap> running, out JMap detail, out string errorCode)
        {
            detail = new JMap();
            List<JMap> list = running == null ? new List<JMap>() : running;
            Dictionary<string, List<object>> buckets =
                new Dictionary<string, List<object>>(StringComparer.OrdinalIgnoreCase);
            for (int f = 0; f < Families.Length; f++) buckets[Families[f]] = new List<object>();
            for (int i = 0; i < list.Count; i++)
            {
                JMap r = list[i];
                if (r == null) continue;
                JMap m = new JMap();
                m.Add("product", r.Str("product", null));
                m.Add("pid", r.Int("pid", 0));
                m.Add("title", r.Str("title", null));
                string fk = Normalize(r.Str("kind", Zwcad));
                List<object> bucket;
                if (!buckets.TryGetValue(fk, out bucket)) { bucket = new List<object>(); buckets[fk] = bucket; }
                bucket.Add(m);
            }
            for (int f = 0; f < Families.Length; f++) detail.Add(Families[f], buckets[Families[f]]);
            return PickKindFor(list, null, out errorCode);
        }

        /// <summary>Does the drawing the caller asked for describe this open document? An absolute
        /// path is matched strictly (full path, case- and slash-insensitive, trailing "\" ignored);
        /// a bare file name is matched against the document name and the basename of its full name.
        /// A same-named file in another folder therefore only matches when no folder was given.</summary>
        internal static bool DocMatches(string wantedDoc, string docFullName, string docName)
        {
            if (string.IsNullOrEmpty(wantedDoc)) return false;
            string wantFull = null;
            string wantName = null;
            try
            {
                if (Path.IsPathRooted(wantedDoc)) wantFull = NormalizeDocPath(wantedDoc);
                wantName = Path.GetFileName(wantedDoc);
            }
            catch (Exception) { }
            if (string.IsNullOrEmpty(wantName)) wantName = wantedDoc;
            if (wantFull != null)
            {
                if (string.IsNullOrEmpty(docFullName)) return false;
                return string.Equals(NormalizeDocPath(docFullName), wantFull, StringComparison.OrdinalIgnoreCase);
            }
            if (string.Equals(docName, wantName, StringComparison.OrdinalIgnoreCase)) return true;
            if (string.IsNullOrEmpty(docFullName)) return false;
            string baseName = null;
            try { baseName = Path.GetFileName(docFullName); }
            catch (Exception) { }
            return baseName != null && string.Equals(baseName, wantName, StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeDocPath(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            string s = p.Trim();
            try { s = Path.GetFullPath(s); } catch (Exception) { }
            return s.Replace('/', '\\').TrimEnd('\\');
        }

        // Which of Families the running list covers. Entries without a "kind" mean zwcad, matching
        // what DetectRunningBoth (and the pre-Kinds resolver) assumed.
        private static bool[] PresentFamilies(List<JMap> running)
        {
            bool[] present = new bool[Families.Length];
            if (running == null) return present;
            for (int i = 0; i < running.Count; i++)
            {
                JMap r = running[i];
                if (r == null) continue;
                string f = FamilyOf(r.Str("kind", Zwcad));
                if (f == null) continue;
                for (int j = 0; j < Families.Length; j++)
                    if (string.Equals(Families[j], f, StringComparison.Ordinal)) present[j] = true;
            }
            return present;
        }
    }
}
