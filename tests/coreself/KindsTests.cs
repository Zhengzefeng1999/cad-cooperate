// KindsTests.cs - offline unit tests for scripts\helper\Kinds.cs: the pure product-family rules
// a GstarCAD-aware request has to get right (alias normalization, process-name matching,
// "which family is running", document ownership matching).
//
// No CAD, no COM, no process enumeration, no file I/O: every assertion runs against plain
// strings and JMap lists, so this suite can never start or attach to a CAD.
//
// Compiled by tests\selftest_lisp.ps1 with:
//   tests\coreself\KindsTests.cs + scripts\helper\Core.cs + scripts\helper\Json.cs
//   + scripts\helper\Kinds.cs
// ASCII only (Chinese via \uXXXX); PASS/FAIL lines; exit code 0 = all pass, 1 = any FAIL.

using System;
using System.Collections.Generic;
using CadHelper;

internal static class KindsTests
{
    private static int _pass;
    private static int _fail;

    // GstarCAD's Chinese names, escaped so this file stays ASCII.
    private const string CjkGstar = "\u6d69\u8fb0";        // 浩辰
    private const string CjkGstarCad = "\u6d69\u8fb0cad";  // 浩辰cad

    private static void Check(string name, bool ok, string detail)
    {
        if (ok) { _pass++; Console.WriteLine("PASS " + name); }
        else
        {
            _fail++;
            Console.WriteLine("FAIL " + name + (detail == null ? "" : " " + detail));
        }
    }

    private static void CheckEq(string name, string actual, string expected)
    {
        Check(name, string.Equals(actual, expected, StringComparison.Ordinal),
            "expected=[" + Show(expected) + "] actual=[" + Show(actual) + "]");
    }

    private static string Show(string s)
    {
        if (s == null) return "<null>";
        string r = "";
        foreach (char c in s)
        {
            if (c == '\n') r += "\\n";
            else if (c == '\r') r += "\\r";
            else if (c == '\t') r += "\\t";
            else r += c;
        }
        return r;
    }

    private static JMap Running(string kind, string product, int pid)
    {
        JMap m = new JMap();
        m.Add("kind", kind);
        m.Add("product", product);
        m.Add("pid", pid);
        m.Add("title", product + " - drawing1.dwg");
        return m;
    }

    internal static int Main()
    {
        try
        {
            RunNormalize();
            RunFamilyOf();
            RunProcessMatching();
            RunPickKindFor();
            RunResolveAnyKindFrom();
            RunDocMatches();
        }
        catch (Exception e)
        {
            Check("harness.unexpected", false, e.GetType().Name + ": " + Show(e.Message));
        }
        int total = _pass + _fail;
        Console.WriteLine("==== KindsTests summary: assertions=" + total + " pass=" + _pass + " fail=" + _fail);
        if (total < 45)
        {
            Console.WriteLine("FAIL coverage.too.few.assertions total=" + total);
            return 1;
        }
        return _fail == 0 ? 0 : 1;
    }

    // ---------------------------------------------------------------- alias normalization
    private static void RunNormalize()
    {
        CheckEq("kinds.normalize.gstarcad", Kinds.Normalize("gstarcad"), "gstarcad");
        CheckEq("kinds.normalize.gcad", Kinds.Normalize("gcad"), "gstarcad");
        CheckEq("kinds.normalize.cjk", Kinds.Normalize(CjkGstar), "gstarcad");
        CheckEq("kinds.normalize.cjk.cad", Kinds.Normalize(CjkGstarCad), "gstarcad");
        CheckEq("kinds.normalize.upper", Kinds.Normalize("GCAD"), "gstarcad");
        CheckEq("kinds.normalize.trimmed", Kinds.Normalize("  GStarCAD  "), "gstarcad");
        CheckEq("kinds.normalize.acad", Kinds.Normalize("acad"), "autocad");
        CheckEq("kinds.normalize.autocad", Kinds.Normalize("AutoCAD"), "autocad");
        CheckEq("kinds.normalize.zwcad", Kinds.Normalize("zwcad"), "zwcad");
        CheckEq("kinds.normalize.zwcad.upper", Kinds.Normalize("ZWCAD"), "zwcad");
        CheckEq("kinds.normalize.empty", Kinds.Normalize(""), "any");
        CheckEq("kinds.normalize.blank", Kinds.Normalize("   "), "any");
        CheckEq("kinds.normalize.null", Kinds.Normalize(null), "any");
        CheckEq("kinds.normalize.star", Kinds.Normalize("*"), "any");
        CheckEq("kinds.normalize.auto", Kinds.Normalize("AUTO"), "any");
        CheckEq("kinds.normalize.unknown.lowered", Kinds.Normalize("ZzTop"), "zztop");

        Check("kinds.isany.empty", Kinds.IsAny(""), "empty not any");
        Check("kinds.isany.null", Kinds.IsAny(null), "null not any");
        Check("kinds.isany.star", Kinds.IsAny("*"), "\"*\" not any");
        Check("kinds.isany.auto", Kinds.IsAny("auto"), "\"auto\" not any");
        Check("kinds.isany.any", Kinds.IsAny("ANY"), "\"ANY\" not any");
        Check("kinds.isany.gstarcad.false", !Kinds.IsAny("gcad"), "gcad reported as any");
        Check("kinds.isany.acad.false", !Kinds.IsAny("acad"), "acad reported as any");
    }

    // ---------------------------------------------------------------- families
    private static void RunFamilyOf()
    {
        CheckEq("kinds.family.zwcad", Kinds.FamilyOf("zwcad"), "zwcad");
        CheckEq("kinds.family.autocad", Kinds.FamilyOf("acad"), "autocad");
        CheckEq("kinds.family.gstarcad", Kinds.FamilyOf("gcad"), "gstarcad");
        CheckEq("kinds.family.gstarcad.cjk", Kinds.FamilyOf(CjkGstarCad), "gstarcad");
        CheckEq("kinds.family.any.null", Kinds.FamilyOf("any"), null);
        CheckEq("kinds.family.empty.null", Kinds.FamilyOf(""), null);
        CheckEq("kinds.family.unknown.null", Kinds.FamilyOf("zwsoap"), null);
        Check("kinds.families.three", Kinds.Families.Length == 3, "count=" + Kinds.Families.Length);
        CheckEq("kinds.families.order", string.Join(",", Kinds.Families), "zwcad,autocad,gstarcad");
    }

    // ---------------------------------------------------------------- process matching
    private static void RunProcessMatching()
    {
        CheckEq("kinds.needle.autocad", Kinds.ProcessNeedle("autocad"), "acad");
        CheckEq("kinds.needle.gstarcad", Kinds.ProcessNeedle("gstarcad"), "gcad");
        CheckEq("kinds.needle.gstarcad.alias", Kinds.ProcessNeedle("gcad"), "gcad");
        CheckEq("kinds.needle.zwcad", Kinds.ProcessNeedle("zwcad"), "zwcad");
        CheckEq("kinds.needle.any.null", Kinds.ProcessNeedle("any"), null);
        CheckEq("kinds.needle.unknown.null", Kinds.ProcessNeedle("zzz"), null);

        Check("kinds.match.gcad.any", Kinds.ProcessMatches("gcad", "any"), "gcad missed by any");
        Check("kinds.match.gcad.gstarcad", Kinds.ProcessMatches("gcad", "gstarcad"), "gcad missed by gstarcad");
        Check("kinds.match.gcad.exe.gstarcad", Kinds.ProcessMatches("gcad.exe", "gstarcad"), "gcad.exe missed");
        Check("kinds.match.gcad.cmdline", Kinds.ProcessMatches("\"F:\\GstarCAD 2025\\gcad.exe\" /Automation", "gstarcad"),
            "full command line missed");
        Check("kinds.match.gcad.zwcad.false", !Kinds.ProcessMatches("gcad", "zwcad"), "gcad matched zwcad");
        Check("kinds.match.gcad.autocad.false", !Kinds.ProcessMatches("gcad", "autocad"),
            "gcad matched autocad - the acad substring trap is back");
        Check("kinds.match.zwcad.any", Kinds.ProcessMatches("ZWCAD", "any"), "ZWCAD missed by any");
        Check("kinds.match.zwcad.zwcad", Kinds.ProcessMatches("ZWCAD", "zwcad"), "ZWCAD missed by zwcad");
        Check("kinds.match.zwcad.gstarcad.false", !Kinds.ProcessMatches("ZWCAD", "gstarcad"), "ZWCAD matched gstarcad");
        Check("kinds.match.acad.any", Kinds.ProcessMatches("acad", "any"), "acad missed by any");
        Check("kinds.match.acad.autocad", Kinds.ProcessMatches("acad", "autocad"), "acad missed by autocad");
        Check("kinds.match.acad.gstarcad.false", !Kinds.ProcessMatches("acad", "gstarcad"), "acad matched gstarcad");
        Check("kinds.match.other.false", !Kinds.ProcessMatches("notepad", "any"), "notepad matched any");
        Check("kinds.match.empty.false", !Kinds.ProcessMatches("", "any"), "empty name matched any");
        Check("kinds.match.null.false", !Kinds.ProcessMatches(null, "any"), "null name matched any");
    }

    // ---------------------------------------------------------------- which family to drive
    private static void RunPickKindFor()
    {
        string code;

        List<JMap> gstarOnly = new List<JMap> { Running("gstarcad", "GstarCAD 2025", 11) };
        CheckEq("kinds.pick.gstarcad.only", Kinds.PickKindFor(gstarOnly, null, out code), "gstarcad");
        CheckEq("kinds.pick.gstarcad.only.code", code, null);

        List<JMap> zwacadOnly = new List<JMap> { Running("zwcad", "ZWCAD 2025", 12) };
        CheckEq("kinds.pick.zwcad.only", Kinds.PickKindFor(zwacadOnly, null, out code), "zwcad");

        List<JMap> both = new List<JMap>
        {
            Running("zwcad", "ZWCAD 2025", 12),
            Running("gstarcad", "GstarCAD 2025", 11)
        };
        CheckEq("kinds.pick.two.families.null", Kinds.PickKindFor(both, null, out code), null);
        CheckEq("kinds.pick.two.families.code", code, "AMBIGUOUS_PRODUCT");

        CheckEq("kinds.pick.empty.null", Kinds.PickKindFor(new List<JMap>(), null, out code), null);
        CheckEq("kinds.pick.empty.code", code, "NO_INSTANCE");
        CheckEq("kinds.pick.null.list.code", Kinds.PickKindFor(null, null, out code), null);
        CheckEq("kinds.pick.null.list.error", code, "NO_INSTANCE");

        JMap owner = new JMap();
        owner.Add("kind", "gstarcad");
        owner.Add("doc", "drawing1.dwg");
        CheckEq("kinds.pick.owner.wins", Kinds.PickKindFor(both, owner, out code), "gstarcad");
        CheckEq("kinds.pick.owner.wins.code", code, null);

        JMap ownerAlias = new JMap();
        ownerAlias.Add("kind", "gcad");
        CheckEq("kinds.pick.owner.alias", Kinds.PickKindFor(both, ownerAlias, out code), "gstarcad");

        JMap ownerNoKind = new JMap();
        ownerNoKind.Add("doc", "drawing1.dwg");
        CheckEq("kinds.pick.owner.without.kind", Kinds.PickKindFor(gstarOnly, ownerNoKind, out code), "gstarcad");

        // version discovery duplicates: two GstarCAD builds are the same family, not a conflict
        List<JMap> gstarTwice = new List<JMap>
        {
            Running("gstarcad", "GstarCAD 2024", 21),
            Running("gstarcad", "GstarCAD 2025", 22)
        };
        CheckEq("kinds.pick.same.family.twice", Kinds.PickKindFor(gstarTwice, null, out code), "gstarcad");
        CheckEq("kinds.pick.same.family.twice.code", code, null);
    }

    // ---------------------------------------------------------------- -App any detail
    private static void RunResolveAnyKindFrom()
    {
        List<JMap> all = new List<JMap>
        {
            Running("zwcad", "ZWCAD 2025", 31),
            Running("acad", "AutoCAD 2021", 32),
            Running("gcad", "GstarCAD 2025", 33)
        };
        JMap detail;
        string code;
        string resolved = Kinds.ResolveAnyKindFrom(all, out detail, out code);
        CheckEq("kinds.resolve.three.families.null", resolved, null);
        CheckEq("kinds.resolve.three.families.code", code, "AMBIGUOUS_PRODUCT");
        Check("kinds.resolve.detail.not.null", detail != null, "detail is null");

        foreach (string fam in Kinds.Families)
        {
            List<object> bucket = detail == null ? null : detail.List(fam);
            Check("kinds.resolve.detail." + fam + ".present", bucket != null, "key missing: " + fam);
            Check("kinds.resolve.detail." + fam + ".count",
                bucket != null && bucket.Count == 1, "count=" + (bucket == null ? -1 : bucket.Count));
        }

        List<object> acadBucket = detail.List("autocad");
        JMap acadItem = acadBucket[0] as JMap;
        Check("kinds.resolve.detail.item.is.jmap", acadItem != null, "item is not a JMap");
        CheckEq("kinds.resolve.detail.item.product", acadItem == null ? null : acadItem.Str("product", null), "AutoCAD 2021");
        Check("kinds.resolve.detail.item.pid", acadItem != null && acadItem.Int("pid", 0) == 32,
            "pid=" + (acadItem == null ? "<none>" : acadItem.Int("pid", 0).ToString()));
        CheckEq("kinds.resolve.detail.item.title", acadItem == null ? null : acadItem.Str("title", null),
            "AutoCAD 2021 - drawing1.dwg");

        List<JMap> none = new List<JMap>();
        JMap emptyDetail;
        CheckEq("kinds.resolve.empty.null", Kinds.ResolveAnyKindFrom(none, out emptyDetail, out code), null);
        CheckEq("kinds.resolve.empty.code", code, "NO_INSTANCE");
        Check("kinds.resolve.empty.detail.keys", emptyDetail != null && emptyDetail.Count == 3,
            "count=" + (emptyDetail == null ? -1 : emptyDetail.Count));
        Check("kinds.resolve.empty.detail.gstarcad.empty",
            emptyDetail != null && emptyDetail.List("gstarcad") != null && emptyDetail.List("gstarcad").Count == 0,
            "gstarcad bucket not empty");

        List<JMap> oneGstar = new List<JMap> { Running("gstarcad", "GstarCAD 2025", 41) };
        JMap oneDetail;
        CheckEq("kinds.resolve.single.family", Kinds.ResolveAnyKindFrom(oneGstar, out oneDetail, out code), "gstarcad");
        CheckEq("kinds.resolve.single.family.code", code, null);
        Check("kinds.resolve.single.detail.zwcad.empty",
            oneDetail != null && oneDetail.List("zwcad") != null && oneDetail.List("zwcad").Count == 0,
            "zwcad bucket not empty for a GstarCAD-only box");
    }

    // ---------------------------------------------------------------- document matching
    private static void RunDocMatches()
    {
        Check("kinds.doc.absolute.equal", Kinds.DocMatches("C:\\Jobs\\A.dwg", "C:\\Jobs\\A.dwg", "A.dwg"),
            "identical paths did not match");
        Check("kinds.doc.absolute.case", Kinds.DocMatches("C:\\Jobs\\A.dwg", "c:\\jobs\\a.dwg", "a.dwg"),
            "case-insensitive path did not match");
        Check("kinds.doc.absolute.slashes", Kinds.DocMatches("C:\\Jobs\\A.dwg", "C:/Jobs/A.dwg", "A.dwg"),
            "forward-slash path did not match");
        Check("kinds.doc.absolute.trailing.slash", Kinds.DocMatches("C:\\Jobs\\A.dwg\\", "C:\\Jobs\\A.dwg", "A.dwg"),
            "trailing backslash was not ignored");
        Check("kinds.doc.absolute.different.dir", !Kinds.DocMatches("D:\\Other\\A.dwg", "C:\\Jobs\\A.dwg", "A.dwg"),
            "same-named file in another folder matched");

        Check("kinds.doc.name.only", Kinds.DocMatches("A.dwg", "C:\\Jobs\\A.dwg", "A.dwg"),
            "bare file name did not match the document name");
        Check("kinds.doc.name.only.case", Kinds.DocMatches("a.dwg", "C:\\Jobs\\A.dwg", "A.DWG"),
            "bare file name is case-sensitive");
        Check("kinds.doc.name.via.full.basename", Kinds.DocMatches("A.dwg", "C:\\Jobs\\A.dwg", "unsaved drawing"),
            "bare file name did not fall back to the basename of FullName");
        Check("kinds.doc.name.different.file", !Kinds.DocMatches("B.dwg", "C:\\Jobs\\A.dwg", "A.dwg"),
            "a different file name matched");

        Check("kinds.doc.empty.wanted", !Kinds.DocMatches("", "C:\\Jobs\\A.dwg", "A.dwg"), "empty wanted doc matched");
        Check("kinds.doc.null.wanted", !Kinds.DocMatches(null, "C:\\Jobs\\A.dwg", "A.dwg"), "null wanted doc matched");
        Check("kinds.doc.null.full.absolute", !Kinds.DocMatches("C:\\Jobs\\A.dwg", null, null),
            "null FullName/Name matched an absolute path");
    }
}
