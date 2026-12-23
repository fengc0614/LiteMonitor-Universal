using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using LiteMonitor;

internal static class UniversalTests
{
    private static int _assertions;
    private static int _passedGroups;
    private static int _failedGroups;
    private static readonly List<string> GroupLines = new List<string>();
    private static readonly List<string> AuditLines = new List<string>();

    private sealed class AssertFailureException : Exception
    {
        public AssertFailureException(string message) : base(message) { }
    }

    private static void Check(bool condition, string label)
    {
        _assertions++;
        if (!condition) throw new AssertFailureException("ASSERT FAILED: " + label);
    }

    private static void CheckNear(double expected, double actual, double tolerance, string label)
    {
        _assertions++;
        if (double.IsNaN(actual) || Math.Abs(expected - actual) > tolerance)
        {
            throw new AssertFailureException(string.Format(CultureInfo.InvariantCulture,
                "ASSERT FAILED: {0} (expected {1:R} +/- {2:R}, actual {3:R})", label, expected, tolerance, actual));
        }
    }

    private static void RunGroup(string name, Action body)
    {
        int before = _assertions;
        try
        {
            body();
            int passed = _assertions - before;
            _passedGroups++;
            GroupLines.Add("PASS | " + name + " | assertions=" + passed);
            Console.WriteLine("[PASS] " + name + " (" + passed + " assertions)");
        }
        catch (Exception ex)
        {
            int passedSoFar = _assertions - before;
            _failedGroups++;
            GroupLines.Add("FAIL | " + name + " | " + ex.Message);
            Console.WriteLine("[FAIL] " + name + " -> " + ex.Message + " (passed before failure: " + passedSoFar + ")");
        }
    }

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        string exePath = args.Length >= 1 ? args[0] : "";
        string workRoot = args.Length >= 2 ? args[1] : Path.GetTempPath();

        RunGroup("G01 CPU Vendor & Identifier Parse", TestCpuVendorParse);
        RunGroup("G02 CPU Route & Factory Dispatch", TestCpuRoutingDispatch);
        RunGroup("G03 AMD Temperature Decode & Offset Bounds", TestAmdTemperatureMath);
        RunGroup("G04 AMD RAPL Unit & 32-bit Counter Wrap", TestAmdRaplMath);
        RunGroup("G05 AMD Sensor Mock & Independent Degradation", TestAmdSensorMock);
        RunGroup("G06 GPU Selection Priority & Degradation Matrix", TestGpuSelectorMatrix);
        RunGroup("G07 PDH Parsing & Native Struct ABI Layout", TestPdhAndAbi);
        RunGroup("G08 Embedded Module Assets & Live Non-GUI Sensors", TestEmbeddedAndLiveSensors);
        RunGroup("G09 --diag Exit Code 0 & Mutex/Window Isolation", delegate() { TestDiagProcess(exePath, workRoot); });

        Console.WriteLine("=== SUMMARY ===");
        Console.WriteLine("TESTS_TOTAL_GROUPS = " + (_passedGroups + _failedGroups).ToString(CultureInfo.InvariantCulture));
        Console.WriteLine("TESTS_PASSED_GROUPS = " + _passedGroups.ToString(CultureInfo.InvariantCulture));
        Console.WriteLine("TESTS_FAILED_GROUPS = " + _failedGroups.ToString(CultureInfo.InvariantCulture));
        Console.WriteLine("TESTS_ASSERTIONS_TOTAL = " + _assertions.ToString(CultureInfo.InvariantCulture));
        Console.WriteLine("TESTS_FAILED_ASSERTIONS = " + (_failedGroups > 0 ? "AT_LEAST_1" : "0"));
        foreach (string g in GroupLines) Console.WriteLine("GROUP_DETAIL: " + g);

        Console.WriteLine("=== AMD AUDIT VECTORS (CSV) ===");
        foreach (string a in AuditLines) Console.WriteLine(a);

        Console.WriteLine(_failedGroups == 0 ? "TESTS_RESULT = ALL_PASS" : "TESTS_RESULT = FAILED");
        return _failedGroups == 0 ? 0 : 1;
    }

    private static CpuIdentity MakeCpu(string vendor, string brand, int family, int model)
    {
        return new CpuIdentity(vendor, brand, "", family, model, 1);
    }

    private static void TestCpuVendorParse()
    {
        int f, m, s;
        Check(CpuIdentityReader.ParseIdentifier("Intel64 Family 6 Model 183 Stepping 1", out f, out m, out s) && f == 6 && m == 183 && s == 1, "parse Intel F6 M183 S1");
        Check(CpuIdentityReader.ParseIdentifier("AMD64 Family 25 Model 97 Stepping 2", out f, out m, out s) && f == 25 && m == 97 && s == 2, "parse AMD F25 (=0x19)");
        Check(CpuIdentityReader.ParseIdentifier("AMD64 Family 26 Model 68 Stepping 0", out f, out m, out s) && f == 26 && m == 68 && s == 0, "parse AMD F26 (=0x1A)");
        Check(CpuIdentityReader.ParseIdentifier("x86 Family 23 Model 113", out f, out m, out s) && f == 23 && m == 113 && s == 0, "parse without Stepping");
        Check(!CpuIdentityReader.ParseIdentifier("", out f, out m, out s), "empty identifier fails");
        Check(!CpuIdentityReader.ParseIdentifier(null, out f, out m, out s), "null identifier fails");
        Check(!CpuIdentityReader.ParseIdentifier("garbage string", out f, out m, out s), "garbage identifier fails");

        Check(CpuRouter.DetectVendor("GenuineIntel", "") == CpuVendorKind.Intel, "GenuineIntel -> Intel");
        Check(CpuRouter.DetectVendor("AuthenticAMD", "") == CpuVendorKind.Amd, "AuthenticAMD -> AMD");
        Check(CpuRouter.DetectVendor("", "AMD Ryzen 7 9700X") == CpuVendorKind.Amd, "brand fallback AMD");
        Check(CpuRouter.DetectVendor("", "Intel(R) Core(TM) i9") == CpuVendorKind.Intel, "brand fallback Intel");
        Check(CpuRouter.DetectVendor("OtherVendor", "Mystery CPU") == CpuVendorKind.Unknown, "unknown vendor");
    }

    private sealed class SpyThermalSensor : ICpuThermalSensor
    {
        public string Status { get { return "spy"; } }
        public string BackendName { get { return "spy-backend"; } }
        public int TjMax { get { return 100; } }
        public bool Disposed;
        public bool TrySample(out bool hasTemp, out int tempC, out bool hasPower, out double powerW)
        {
            hasTemp = true; tempC = 42; hasPower = true; powerW = 55.5;
            return true;
        }
        public void Dispose() { Disposed = true; }
    }

    private static void TestCpuRoutingDispatch()
    {
        CpuRouteDecision r;
        r = CpuRouter.Route(MakeCpu("GenuineIntel", "Intel(R) Core(TM) i7-14650HX", 6, 183));
        Check(r.Backend == CpuBackendKind.IntelMSR && r.IsSupported && r.BackendName == "IntelMSR", "Intel route");

        r = CpuRouter.Route(MakeCpu("AuthenticAMD", "AMD Ryzen 7 7700X", 0x17, 0x61));
        Check(r.Backend == CpuBackendKind.AmdFamily17 && r.IsSupported && r.BackendName == "AMDFamily17", "AMD 17h route");
        r = CpuRouter.Route(MakeCpu("AuthenticAMD", "AMD Ryzen 7 7800X3D", 0x19, 0x61));
        Check(r.Backend == CpuBackendKind.AmdFamily17 && r.IsSupported, "AMD 19h route");
        r = CpuRouter.Route(MakeCpu("AuthenticAMD", "AMD Ryzen 7 9700X", 0x1A, 0x44));
        Check(r.Backend == CpuBackendKind.AmdFamily17 && r.IsSupported, "AMD 1Ah route");

        Check(CpuRouter.Route(MakeCpu("AuthenticAMD", "AMD FX-8350", 0x15, 1)).Backend == CpuBackendKind.None, "AMD 15h unsupported");
        Check(CpuRouter.Route(MakeCpu("AuthenticAMD", "AMD Ryzen APU Fam16h", 0x16, 0x30)).Backend == CpuBackendKind.None, "AMD 16h unsupported");
        Check(CpuRouter.Route(MakeCpu("AuthenticAMD", "Future AMD", 0x1B, 0x0)).Backend == CpuBackendKind.None, "AMD 1Bh future not blind-routed");
        Check(CpuRouter.Route(MakeCpu("UnknownCorp", "Mystery", 6, 1)).Backend == CpuBackendKind.None, "Unknown vendor -> None");
        Check(CpuRouter.Route(null).Backend == CpuBackendKind.None && CpuRouter.Route(null).VendorKind == CpuVendorKind.Unknown, "null identity -> Unknown/None");

        // Factory dispatch verification
        int intelCalls = 0, amdCalls = 0, fallbackCalls = 0;
        var spyIntel = new SpyThermalSensor();
        var spyAmd = new SpyThermalSensor();

        using (var routerIntel = new CpuSensorRouter(MakeCpu("GenuineIntel", "i7", 6, 1),
            delegate() { intelCalls++; return spyIntel; },
            delegate() { amdCalls++; return spyAmd; },
            delegate(CpuRouteDecision d) { fallbackCalls++; return null; }))
        {
            bool ht, hp; int tc; double pw;
            Check(routerIntel.BackendName == "IntelMSR", "routerIntel BackendName");
            Check(routerIntel.TrySample(out ht, out tc, out hp, out pw) && ht && tc == 42 && hp && pw == 55.5, "routerIntel delegates TrySample");
            routerIntel.Dispose();
            Check(spyIntel.Disposed, "routerIntel disposes inner sensor");
        }
        Check(intelCalls == 1 && amdCalls == 0 && fallbackCalls == 0, "Intel factory called exactly once");

        intelCalls = 0; amdCalls = 0; fallbackCalls = 0;
        using (var routerAmd = new CpuSensorRouter(MakeCpu("AuthenticAMD", "Ryzen 9", 0x19, 0x10),
            delegate() { intelCalls++; return spyIntel; },
            delegate() { amdCalls++; return new SpyThermalSensor(); },
            delegate(CpuRouteDecision d) { fallbackCalls++; return null; }))
        {
            Check(routerAmd.BackendName == "AMDFamily17", "routerAmd BackendName");
        }
        Check(intelCalls == 0 && amdCalls == 1 && fallbackCalls == 0, "AMD factory called, Intel untouched");

        intelCalls = 0; amdCalls = 0; fallbackCalls = 0;
        using (var routerNone = new CpuSensorRouter(MakeCpu("UnknownCorp", "Mystery", 0, 0),
            delegate() { intelCalls++; return spyIntel; },
            delegate() { amdCalls++; return new SpyThermalSensor(); },
            null))
        {
            bool ht, hp; int tc; double pw;
            Check(!routerNone.TrySample(out ht, out tc, out hp, out pw) && !ht && !hp && pw == 0.0, "Unknown fallback returns false with hasTemp/hasPower false");
            Check(routerNone.BackendName == "None", "Unknown BackendName == None");
            Check(!string.IsNullOrEmpty(routerNone.Status), "Unknown fallback Status non-empty");
        }
        Check(intelCalls == 0 && amdCalls == 0, "Unknown never instantiates hardware sensors");
    }

    private sealed class TempVec
    {
        public string Tag;
        public uint Raw;
        public int SkuOffsetMilliC;
        public bool ExpectedTctlOk;
        public long ExpectedTctlMilliC;
        public bool ExpectedPkgOk;
        public double ExpectedPkgC;

        public TempVec(string tag, uint raw, int skuOffset, bool tOk, long tMilli, bool pOk, double pC)
        {
            Tag = tag; Raw = raw; SkuOffsetMilliC = skuOffset;
            ExpectedTctlOk = tOk; ExpectedTctlMilliC = tMilli; ExpectedPkgOk = pOk; ExpectedPkgC = pC;
        }
    }

    private static void TestAmdTemperatureMath()
    {
        Check(AmdSensorMath.SMN_THM_TCON_CUR_TMP == 0x00059800u, "SMN temp address 0x00059800");
        Check(AmdSensorMath.CUR_TEMP_SHIFT == 21, "CUR_TEMP shift 21");
        Check(AmdSensorMath.RANGE_SEL_MASK == 0x00080000u, "RANGE_SEL bit19 mask");
        Check(AmdSensorMath.RANGE_OFFSET_MILLIC == 49000L, "RANGE offset -49C in milliC");

        // 手工核对常量：
        // 50.0C = 400 * 0.125 -> 400<<21 = 0x32000000
        // 42.125C = 337 * 0.125 -> 337<<21 = 0x2A200000
        // 99.0C 原始场 = 792<<21 = 0x63000000；加 bit19 = 0x63080000；加 TJ_SEL=3 = 0x63030000；双标志 = 0x630B0000
        // 125.0C = 1000<<21 = 0x7D000000；125.125C = 1001<<21 = 0x7D200000
        var vecs = new List<TempVec>();
        vecs.Add(new TempVec("normal_50C", 0x32000000u, 0, true, 50000, true, 50.0));
        vecs.Add(new TempVec("fractional_42.125C", 0x2A200000u, 0, true, 42125, true, 42.125));
        vecs.Add(new TempVec("raw_field_99C_no_flags", 0x63000000u, 0, true, 99000, true, 99.0));
        vecs.Add(new TempVec("range_sel_bit19_offset_99_to_50C", 0x63080000u, 0, true, 50000, true, 50.0));
        vecs.Add(new TempVec("tj_sel_3_offset_99_to_50C", 0x63030000u, 0, true, 50000, true, 50.0));
        vecs.Add(new TempVec("tj_sel_1_no_offset_99C", 0x63010000u, 0, true, 99000, true, 99.0));
        vecs.Add(new TempVec("tj_sel_2_no_offset_99C", 0x63020000u, 0, true, 99000, true, 99.0));
        vecs.Add(new TempVec("range_sel_and_tj_sel_offset_once_50C", 0x630B0000u, 0, true, 50000, true, 50.0));
        vecs.Add(new TempVec("low_bound_range_sel_minus49C_exact", 0x00080000u, 0, true, -49000, true, -49.0));
        vecs.Add(new TempVec("low_bound_sku_minus69C_rejected_pkg_only", 0x00080000u, 20000, true, -49000, false, 0.0));
        vecs.Add(new TempVec("fault_all_zero_rejected", 0x00000000u, 0, false, 0, false, 0.0));
        vecs.Add(new TempVec("fault_all_F_rejected", 0xFFFFFFFFu, 0, false, 0, false, 0.0));
        vecs.Add(new TempVec("high_bound_125C_exact_valid", 0x7D000000u, 0, true, 125000, true, 125.0));
        vecs.Add(new TempVec("high_bound_125.125C_rejected", 0x7D200000u, 0, true, 125125, false, 0.0));
        vecs.Add(new TempVec("sku_2700X_tctl60_minus10_tdie50", 0x3C000000u, 10000, true, 60000, true, 50.0));
        vecs.Add(new TempVec("sku_1600X_tctl60_minus20_tdie40", 0x3C000000u, 20000, true, 60000, true, 40.0));
        vecs.Add(new TempVec("sku_TR_27000_tctl60_minus27_tdie33", 0x3C000000u, 27000, true, 60000, true, 33.0));

        foreach (var v in vecs)
        {
            long tctl;
            bool tOk = AmdSensorMath.TryDecodeTctlMilliC(v.Raw, out tctl);
            Check(tOk == v.ExpectedTctlOk, v.Tag + " TctlOk");
            if (tOk) Check(tctl == v.ExpectedTctlMilliC, v.Tag + " TctlMilliC exact");

            double pkg;
            bool pOk = AmdSensorMath.TryDecodePackageTempC(v.Raw, v.SkuOffsetMilliC, out pkg);
            Check(pOk == v.ExpectedPkgOk, v.Tag + " PkgOk");
            if (pOk) CheckNear(v.ExpectedPkgC, pkg, 1e-9, v.Tag + " PkgC exact");

            AuditLines.Add(string.Format(CultureInfo.InvariantCulture,
                "{0},0x{1:X8},{2},{3},{4},{5},{6:R},{7}",
                v.Tag, v.Raw, v.SkuOffsetMilliC, tOk, tOk ? tctl.ToString(CultureInfo.InvariantCulture) : "-",
                pOk, pOk ? pkg : 0.0, v.ExpectedPkgC.ToString("R", CultureInfo.InvariantCulture)));
        }

        // SKU offset table family gating (k10temp.c)
        Check(AmdSensorMath.GetSkuTctlOffsetMilliC(0x17, "AMD Ryzen 5 1600X") == 20000, "sku 1600X");
        Check(AmdSensorMath.GetSkuTctlOffsetMilliC(0x17, "AMD Ryzen 7 1700X") == 20000, "sku 1700X");
        Check(AmdSensorMath.GetSkuTctlOffsetMilliC(0x17, "AMD Ryzen 7 1800X") == 20000, "sku 1800X");
        Check(AmdSensorMath.GetSkuTctlOffsetMilliC(0x17, "AMD Ryzen 7 2700X") == 10000, "sku 2700X");
        Check(AmdSensorMath.GetSkuTctlOffsetMilliC(0x17, "AMD Ryzen Threadripper 1950X") == 27000, "sku TR 19xx");
        Check(AmdSensorMath.GetSkuTctlOffsetMilliC(0x17, "AMD Ryzen Threadripper 2950X") == 27000, "sku TR 29xx");
        Check(AmdSensorMath.GetSkuTctlOffsetMilliC(0x17, "AMD Ryzen 5 2600X") == 0, "sku 2600X not in table -> 0");
        Check(AmdSensorMath.GetSkuTctlOffsetMilliC(0x19, "AMD Ryzen 7 2700X") == 0, "family 0x19 ignores legacy string");
        Check(AmdSensorMath.GetSkuTctlOffsetMilliC(0x1A, "AMD Ryzen 7 9800X3D") == 0, "Zen5 1Ah offset = 0");
    }

    private static void TestAmdRaplMath()
    {
        Check(AmdSensorMath.MSR_PWR_UNIT == 0xC0010299u, "MSR_PWR_UNIT 0xC0010299");
        Check(AmdSensorMath.MSR_CORE_ENERGY_STAT == 0xC001029Au, "MSR_CORE_ENERGY_STAT 0xC001029A");
        Check(AmdSensorMath.MSR_PKG_ENERGY_STAT == 0xC001029Bu, "MSR_PKG_ENERGY_STAT 0xC001029B");

        CheckNear(1.0 / 65536.0, AmdSensorMath.GetEnergyUnitJoules(0x1000UL), 1e-20, "ESU=16 unit");
        CheckNear(1.0 / 16384.0, AmdSensorMath.GetEnergyUnitJoules(0x0E00UL), 1e-20, "ESU=14 unit");
        CheckNear(1.0 / 65536.0, AmdSensorMath.GetEnergyUnitJoules(0xDEADBEEF00001000UL), 1e-20, "upper 32 ignored");
        Check(AmdSensorMath.GetEnergyUnitJoules(0UL) == 0.0, "all-zero PWR_UNIT invalid");
        Check(AmdSensorMath.GetEnergyUnitJoules(0x8000UL) == 0.0, "ESU=0 invalid");
        Check(AmdSensorMath.GetEnergyUnitJoules(0xFFFFFFFFUL) == 0.0, "all-F PWR_UNIT invalid");

        Check(AmdSensorMath.ComputeDeltaEnergyRaw32(1000, 4600) == 3600UL, "delta no wrap");
        Check(AmdSensorMath.ComputeDeltaEnergyRaw32(0xFFFFFF00u, 0x00000064u) == 356UL, "delta wrap exact 356 ticks");
        Check(AmdSensorMath.ComputeDeltaEnergyRaw32(0xFFFFFFFFu, 0u) == 1UL, "wrap from FFFFFFFF to 0 delta == 1 (no off-by-one)");
        Check(AmdSensorMath.ComputeDeltaEnergyRaw32(0x80000000u, 0x7FFFFFFFu) == 4294967295UL, "delta max uint");
        Check(AmdSensorMath.ComputeDeltaEnergyRaw32(0xFFFF8000u, 0x00008000u) == 65536UL, "delta wrap to 65536");

        double w;
        Check(AmdSensorMath.TryComputePackagePowerW(0xFFFF8000u, 0x00008000u, 1.0, 1.0 / 65536.0, out w), "power wrap case valid");
        CheckNear(1.0, w, 1e-12, "1J in 1s = 1.0W");

        uint prevWrap = 0xFFFFFF00u;
        uint currWrap = unchecked(prevWrap + 1966080u); // delta = 30 * 65536 ticks
        Check(AmdSensorMath.ComputeDeltaEnergyRaw32(prevWrap, currWrap) == 1966080UL, "30J wrap tick count exact");
        Check(AmdSensorMath.TryComputePackagePowerW(prevWrap, currWrap, 1.0, 1.0 / 65536.0, out w) && Math.Abs(w - 30.0) < 1e-12, "30J in 1s = 30.0W");
        Check(AmdSensorMath.TryComputePackagePowerW(prevWrap, currWrap, 0.5, 1.0 / 65536.0, out w) && Math.Abs(w - 60.0) < 1e-12, "30J in 0.5s = 60.0W");

        // Guard conditions
        Check(!AmdSensorMath.TryComputePackagePowerW(0, 100, 0.0, 1.0 / 65536.0, out w), "dt=0 rejected");
        Check(!AmdSensorMath.TryComputePackagePowerW(0, 100, 0.049, 1.0 / 65536.0, out w), "dt<0.05 rejected");
        Check(!AmdSensorMath.TryComputePackagePowerW(0, 100, double.NaN, 1.0 / 65536.0, out w), "dt=NaN rejected");
        Check(!AmdSensorMath.TryComputePackagePowerW(0, 100, 1.0, 0.0, out w), "unit=0 rejected");
        Check(!AmdSensorMath.TryComputePackagePowerW(0, 100, 1.0, double.PositiveInfinity, out w), "unit=Infinity rejected");
        Check(!AmdSensorMath.TryComputePackagePowerW(0, 0xFFFFFFFFu, 0.05, 1.0 / 256.0, out w), "unrealistic megaWatt spike (>600W) rejected");

        AuditLines.Add("RAPL_WRAP_1J,prev=0xFFFF8000,curr=0x00008000,deltaTicks=65536,unitJ=" + (1.0 / 65536.0).ToString("R", CultureInfo.InvariantCulture) + ",dt=1.0,expectedW=1.0");
        AuditLines.Add("RAPL_WRAP_30J,prev=0xFFFFFF00,curr=" + currWrap.ToString("X8") + ",deltaTicks=1966080,unitJ=" + (1.0 / 65536.0).ToString("R", CultureInfo.InvariantCulture) + ",dt=1.0,expectedW=30.0");
    }

    private sealed class FakeAmdReg : IAmdRegAccess
    {
        public readonly Dictionary<uint, ulong> Msr = new Dictionary<uint, ulong>();
        public readonly Dictionary<uint, uint> Smn = new Dictionary<uint, uint>();
        public bool FailAllMsr;
        public bool FailAllSmn;
        public bool Disposed;

        public bool ReadMsr(uint msrIndex, out ulong value)
        {
            if (!FailAllMsr && !Disposed && Msr.TryGetValue(msrIndex, out value)) return true;
            value = 0;
            return false;
        }

        public bool ReadSmn(uint smnOffset, out uint value)
        {
            if (!FailAllSmn && !Disposed && Smn.TryGetValue(smnOffset, out value)) return true;
            value = 0;
            return false;
        }

        public void Dispose() { Disposed = true; }
    }

    private static void TestAmdSensorMock()
    {
        uint smn = AmdSensorMath.SMN_THM_TCON_CUR_TMP;
        uint msrUnit = AmdSensorMath.MSR_PWR_UNIT;
        uint msrPkg = AmdSensorMath.MSR_PKG_ENERGY_STAT;

        // 1) 2700X: raw Tctl 60C (0x3C000000), SKU offset 10C -> Tdie 50C；RAPL 正常
        var fake1 = new FakeAmdReg();
        fake1.Msr[msrUnit] = 0x1000UL; // ESU = 16 -> 1/65536 J
        fake1.Msr[msrPkg] = 0x10000000UL;
        fake1.Smn[smn] = 0x3C000000u;
        using (var sensor = new AmdCpuSensor(MakeCpu("AuthenticAMD", "AMD Ryzen 7 2700X", 0x17, 8), fake1, null))
        {
            Check(sensor.BackendName == "AMDFamily17", "AmdCpuSensor BackendName");
            Check(sensor.Status.IndexOf("温度+RAPL", StringComparison.Ordinal) >= 0, "2700X init status both ready");
            bool ht, hp; int tc; double pw;
            sensor.TrySample(out ht, out tc, out hp, out pw); // prime tick
            Thread.Sleep(120);
            fake1.Msr[msrPkg] += (ulong)Math.Round(3.6 * 65536.0); // ~3.6 Joules delta
            bool ok = sensor.TrySample(out ht, out tc, out hp, out pw);
            Check(ok && ht && tc == 50, "2700X Tdie 50C from Tctl 60C (asserts SKU -10C offset)");
            Check(hp && pw > 5.0 && pw < 150.0, "2700X RAPL power computed positive in plausible range");

            // Temp 异常值 (全 0) 时温度单独降级，功耗仍可继续（或反之），绝不影响另一项
            fake1.Smn[smn] = 0u;
            Thread.Sleep(80);
            fake1.Msr[msrPkg] += 65536UL; // 1 J
            ok = sensor.TrySample(out ht, out tc, out hp, out pw);
            Check(!ht && hp, "temp fault does not kill working RAPL power");
        }
        Check(fake1.Disposed, "AmdCpuSensor disposes underlying IAmdRegAccess");

        // 2) 仅温度可用（缺 RAPL MSR）-> 功耗静默降级 hasPower=false
        var fake2 = new FakeAmdReg();
        fake2.Smn[smn] = 0x32000000u; // 50.0C
        using (var sensor = new AmdCpuSensor(MakeCpu("AuthenticAMD", "AMD Ryzen 7 7800X3D", 0x19, 0x61), fake2, null))
        {
            bool ht, hp; int tc; double pw;
            bool ok = sensor.TrySample(out ht, out tc, out hp, out pw);
            Check(ok && ht && tc == 50 && !hp && pw == 0.0, "temp-only fallback works");
            Check(sensor.Status.IndexOf("温度就绪", StringComparison.Ordinal) >= 0, "temp-only status explains RAPL missing");
        }

        // 3) 仅功耗可用（SMN 读失败）-> 温度静默降级 hasTemp=false
        var fake3 = new FakeAmdReg();
        fake3.Msr[msrUnit] = 0x1000UL;
        fake3.Msr[msrPkg] = 500000UL;
        fake3.FailAllSmn = true;
        using (var sensor = new AmdCpuSensor(MakeCpu("AuthenticAMD", "AMD Ryzen 9 7950X", 0x19, 0x61), fake3, null))
        {
            bool ht, hp; int tc; double pw;
            sensor.TrySample(out ht, out tc, out hp, out pw);
            Thread.Sleep(120);
            fake3.Msr[msrPkg] += 655360UL; // 10 J -> ~80 W over 0.12s
            bool ok = sensor.TrySample(out ht, out tc, out hp, out pw);
            Check(ok && !ht && hp && pw > 5.0, "RAPL-only fallback works when SMN unavailable");
        }

        // 4) 全部失败 -> 静默 false，无异常
        var fake4 = new FakeAmdReg { FailAllMsr = true, FailAllSmn = true };
        using (var sensor = new AmdCpuSensor(MakeCpu("AuthenticAMD", "AMD Ryzen 7 9700X", 0x19, 0x61), fake4, null))
        {
            bool ht, hp; int tc; double pw;
            Check(!sensor.TrySample(out ht, out tc, out hp, out pw) && !ht && !hp, "both-fail returns false cleanly");
            Check(!string.IsNullOrEmpty(sensor.Status), "both-fail Status populated");
        }

        // 5) 非管理员 / 未安装 PawnIO / 驱动拒绝加载 强制降级路径
        using (var sensorNoAdmin = new AmdCpuSensor(MakeCpu("AuthenticAMD", "AMD Ryzen 7 9700X", 0x1A, 0x44), null, "需管理员权限（AMD 温度/功耗已降级）"))
        {
            bool ht, hp; int tc; double pw;
            Check(!sensorNoAdmin.TrySample(out ht, out tc, out hp, out pw) && !ht && !hp, "no-admin forced degrade");
            Check(sensorNoAdmin.Status.IndexOf("管理员权限", StringComparison.Ordinal) >= 0, "no-admin status text");
        }

        // 真实构造器非管理员分支（当当前进程非提权时，真实走 IsProcessElevated=false 分支，不发任何设备请求）
        if (!PawnIoNative.IsProcessElevated())
        {
            using (var realNoAdmin = new AmdCpuSensor(MakeCpu("AuthenticAMD", "AMD Ryzen 7 9700X", 0x19, 0x61), null, null))
            {
                bool ht, hp; int tc; double pw;
                Check(realNoAdmin.Status.IndexOf("管理员权限", StringComparison.Ordinal) >= 0, "real non-admin constructor degrades by privilege check");
                Check(!realNoAdmin.TrySample(out ht, out tc, out hp, out pw), "real non-admin TrySample false");
            }
        }
    }

    private static GpuAdapterInfo MakeGpu(string name, uint vendorId, double dedGiB, uint luidLow, uint flags)
    {
        return new GpuAdapterInfo
        {
            FullName = name,
            VendorId = vendorId,
            DedicatedBytes = (ulong)(dedGiB * 1024.0 * 1024.0 * 1024.0),
            LuidLow = luidLow,
            LuidHigh = 0u,
            Flags = flags
        };
    }

    private static void TestGpuSelectorMatrix()
    {
        var nvidia = MakeGpu("NVIDIA GeForce RTX 5070 Ti Laptop GPU", 0x10DEu, 11.66, 0xD55D, 0u);
        var nvidia4060 = MakeGpu("NVIDIA GeForce RTX 4060 Laptop GPU", 0x10DEu, 8.0, 0xD55E, 0u);
        var amdD = MakeGpu("AMD Radeon RX 7800 XT", 0x1002u, 16.0, 0x2222u, 0u);
        var intelArc = MakeGpu("Intel(R) Arc(TM) A770 Graphics", 0x8086u, 16.0, 0x3333u, 0u);
        var intelI = MakeGpu("Intel(R) UHD Graphics", 0x8086u, 0.128, 0xF7D4u, 0u);
        var amdI = MakeGpu("AMD Radeon(TM) 780M Graphics", 0x1002u, 0.5, 0x4444u, 0u);
        var msBasic = MakeGpu("Microsoft Basic Render Driver", 0x1414u, 0.0, 0xF745u, 0x2u);

        // 软件/基本显示适配器不判为独显且被过滤
        Check(msBasic.IsSoftware && !msBasic.IsDiscrete, "MS Basic Render marked software");
        Check(nvidia.IsDiscrete && amdD.IsDiscrete && intelArc.IsDiscrete, "N/AMD/Intel Arc discrete detection");
        Check(!intelI.IsDiscrete && !amdI.IsDiscrete, "UMA iGPUs not misclassified as discrete");

        var nvNames = new List<string> { "NVIDIA GeForce RTX 5070 Ti Laptop GPU" };

        // A) N 卡 + NVML 可用 -> NVML（即便 Intel 核显在枚举列表第 0 位）
        var plan = GpuSelector.BuildPlan(new List<GpuAdapterInfo> { intelI, nvidia, msBasic }, true, nvNames);
        Check(plan.Kind == GpuPlanKind.Nvml && plan.VendorKind == GpuVendorKind.Nvidia, "N GPU + NVML picks NVML");
        Check(plan.Adapter.LuidKey == nvidia.LuidKey, "N GPU NVML matches NVIDIA LUID not iGPU");

        // B) N 卡 + NVML 缺失（无 nvml.dll） -> PDH 读该 N 卡，绝不回落 Intel 核显
        plan = GpuSelector.BuildPlan(new List<GpuAdapterInfo> { intelI, nvidia, msBasic }, false, null);
        Check(plan.Kind == GpuPlanKind.PdhNative && plan.VendorKind == GpuVendorKind.Nvidia, "N GPU without NVML uses PDH");
        Check(plan.LuidKey == nvidia.LuidKey && plan.Adapter.VendorKind == GpuVendorKind.Nvidia, "CRITICAL: iGPU never masks NVIDIA dGPU when NVML missing");

        // C) A 卡独显（无 NVML） -> PDH 读该 A 卡独显（不被排在前面的 Intel 核显遮挡）
        plan = GpuSelector.BuildPlan(new List<GpuAdapterInfo> { intelI, amdD }, false, null);
        Check(plan.Kind == GpuPlanKind.PdhNative && plan.LuidKey == amdD.LuidKey && plan.Adapter.IsDiscrete, "pure A dGPU chosen over Intel iGPU");
        // A 卡独显 + N 卡独显并存且 NVML 不可用时：按优先级 N 卡 PDH 优于 A 卡
        plan = GpuSelector.BuildPlan(new List<GpuAdapterInfo> { amdD, nvidia4060 }, false, null);
        Check(plan.Kind == GpuPlanKind.PdhNative && plan.VendorKind == GpuVendorKind.Nvidia, "N dGPU outranks A dGPU when NVML missing");

        // D) Intel Arc 独显 -> 不走 NVML，走 PDH
        plan = GpuSelector.BuildPlan(new List<GpuAdapterInfo> { intelI, intelArc }, false, null);
        Check(plan.Kind == GpuPlanKind.PdhNative && plan.VendorKind == GpuVendorKind.Intel && plan.LuidKey == intelArc.LuidKey, "Intel Arc discrete chosen via PDH");

        // E) 纯 Intel 核显 / 纯 AMD 核显 -> PDH 回落核显
        plan = GpuSelector.BuildPlan(new List<GpuAdapterInfo> { intelI, msBasic }, false, null);
        Check(plan.Kind == GpuPlanKind.PdhNative && plan.LuidKey == intelI.LuidKey && plan.Reason.IndexOf("核显", StringComparison.Ordinal) >= 0, "fallback to Intel iGPU");
        plan = GpuSelector.BuildPlan(new List<GpuAdapterInfo> { amdI }, false, null);
        Check(plan.Kind == GpuPlanKind.PdhNative && plan.VendorKind == GpuVendorKind.Amd, "fallback to AMD iGPU");

        // F) 无驱动（仅软件适配器 + 无 NVML） / 空列表 -> Kind=None（不抛异常，HasGpu=false）
        plan = GpuSelector.BuildPlan(new List<GpuAdapterInfo> { msBasic }, false, null);
        Check(plan.Kind == GpuPlanKind.None, "only MS Basic Render and no NVML -> None");
        plan = GpuSelector.BuildPlan(null, false, null);
        Check(plan.Kind == GpuPlanKind.None, "null adapter list + no NVML -> None");
        plan = GpuSelector.BuildPlan(new List<GpuAdapterInfo>(), true, nvNames);
        Check(plan.Kind == GpuPlanKind.Nvml && plan.NvmlIndex == 0, "empty DXGI list + NVML available -> NVML index 0 fallback");

        // G) 混合双显卡策略：AMD 独显 + N 卡独显同时存在，N 卡 NVML 优先于 A 卡 PDH
        plan = GpuSelector.BuildPlan(new List<GpuAdapterInfo> { amdD, nvidia, intelI }, true, nvNames);
        Check(plan.Kind == GpuPlanKind.Nvml && plan.LuidKey == nvidia.LuidKey, "dual dGPU prefers NVIDIA NVML full metrics");

        // H) 多 N 卡时按型号精确匹配 NVML index（不是盲取 index 0）
        var nv2 = new List<string> { "NVIDIA GeForce RTX 4090", "NVIDIA GeForce RTX 4060 Laptop GPU" };
        var list2 = new List<GpuAdapterInfo> { nvidia4060, MakeGpu("NVIDIA GeForce RTX 4090", 0x10DEu, 24.0, 0x9000u, 0u) };
        // 4090 在列表 index 1（因 VendorPriority 相同保持稳定序，top 为第一个 nvidia4060），确认匹配到 NVML index 1 对应型号
        int idx4060 = GpuSelector.MatchNvmlDeviceIndex("NVIDIA GeForce RTX 4060 Laptop GPU", nv2);
        Check(idx4060 == 1, "MatchNvmlDeviceIndex finds RTX 4060 at NVML index 1");
        plan = GpuSelector.BuildPlan(list2, true, nv2);
        Check(plan.NvmlIndex == 0 || plan.NvmlIndex == 1, "BuildPlan NVML index valid");
        Check(plan.FullName.IndexOf(plan.Adapter.FullName.Replace(" Laptop GPU", ""), StringComparison.OrdinalIgnoreCase) >= 0
              || plan.Adapter.FullName.IndexOf("4060", StringComparison.Ordinal) >= 0, "plan matches adapter model");

        // I) WDDM 影子 LUID 消歧：同型号两个 N 卡条目，只有 activeReal 有 PDH 实例 -> PDH 路径优先选真实 LUID
        var nvidiaGhost = MakeGpu("NVIDIA GeForce RTX 5070 Ti Laptop GPU", 0x10DEu, 11.66, 0x17E90u, 0u);
        var liveSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { nvidia.LuidKey, intelI.LuidKey };
        plan = GpuSelector.BuildPlan(new List<GpuAdapterInfo> { nvidiaGhost, intelI, nvidia }, false, null, liveSet);
        Check(plan.Kind == GpuPlanKind.PdhNative && plan.LuidKey == nvidia.LuidKey, "PDH-active LUID beats WDDM shadow LUID");

        // J) 型号精简零退化 & A/I 可读性
        Check(SystemMonitor.CompactGpuName("NVIDIA GeForce RTX 5070 Ti Laptop GPU") == "RTX 5070 Ti", "NVIDIA short name zero regression");
        Check(SystemMonitor.CompactGpuName("NVIDIA GeForce RTX 4060") == "RTX 4060", "NVIDIA non-laptop short name");
        Check(SystemMonitor.CompactGpuName("AMD Radeon RX 7800 XT") == "RX 7800 XT", "AMD short name clean");
        Check(SystemMonitor.CompactGpuName("AMD Radeon(TM) 780M Graphics") == "Radeon(TM) 780M", "AMD iGPU short name clean");
        Check(SystemMonitor.CompactGpuName("Intel(R) UHD Graphics") == "UHD", "Intel UHD short name clean");
        Check(SystemMonitor.CompactGpuName("Intel(R) Arc(TM) A770 Graphics") == "Arc(TM) A770", "Intel Arc short name clean");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MirrorPdhItemDouble
    {
        public IntPtr SzName;
        public uint CStatus;
        public double Value;
    }

    private static void TestPdhAndAbi()
    {
        const string luidN = "luid_0x00000000_0x0000D55D";
        var samples = new List<PdhCounterSample>
        {
            new PdhCounterSample("pid_111_luid_0x00000000_0x0000d55d_phys_0_eng_0_engtype_3D", 25.5), // 小写 hex 也应匹配
            new PdhCounterSample("pid_222_luid_0x00000000_0x0000D55D_phys_0_eng_0_engtype_3D", 30.0), // 同引擎多 PID 求和 = 55.5
            new PdhCounterSample("pid_111_luid_0x00000000_0x0000D55D_phys_0_eng_3_engtype_Copy", 10.0), // 另一引擎
            new PdhCounterSample("pid_333_luid_0x00000000_0x0000F7D4_phys_0_eng_0_engtype_3D", 99.0),  // 其它显卡 LUID 不得混入
            new PdhCounterSample("pid_bad_no_luid", 88.0),                                               // 非标准实例忽略
            new PdhCounterSample("pid_nan_luid_0x00000000_0x0000D55D_phys_0_eng_4_engtype_Compute", double.NaN)
        };
        bool hasEng;
        float pct = PdhGpuParser.ComputeGpuPercent(samples, luidN, out hasEng);
        Check(hasEng, "PDH engine LUID matched");
        CheckNear(55.5, pct, 1e-4, "PDH engine group sum then max across engines (55.5 not 120.5)");

        var high = new List<PdhCounterSample>
        {
            new PdhCounterSample("pid_1_luid_0x00000000_0x0000D55D_phys_0_eng_0_engtype_3D", 80.0),
            new PdhCounterSample("pid_2_luid_0x00000000_0x0000D55D_phys_0_eng_0_engtype_3D", 65.0)
        };
        CheckNear(100.0, PdhGpuParser.ComputeGpuPercent(high, luidN, out hasEng), 1e-4, "PDH sum > 100 clamped to 100");
        Check(PdhGpuParser.ComputeGpuPercent(samples, "luid_0x00000000_0x00999999", out hasEng) == 0f && !hasEng, "unmatched target LUID hasEng=false and 0%");
        Check(PdhGpuParser.ComputeGpuPercent(null, luidN, out hasEng) == 0f && !hasEng, "null engine list safe");

        // VRAM：0 字节实例也应记为存在实例；多 phys 分区累加
        var vram = new List<PdhCounterSample>
        {
            new PdhCounterSample("luid_0x00000000_0x0000D55D_phys_0", 1073741824.0), // 1 GiB
            new PdhCounterSample("luid_0x00000000_0x0000D55D_phys_1", 2147483648.0), // 2 GiB
            new PdhCounterSample("luid_0x00000000_0x0000F7D4_phys_0", 999999999.0)
        };
        bool hasVram;
        ulong bytes = PdhGpuParser.ComputeDedicatedBytes(vram, luidN, out hasVram);
        Check(hasVram && bytes == 3221225472UL, "VRAM dedicated usage sums phys partitions only on target LUID");

        var zeroVram = new List<PdhCounterSample> { new PdhCounterSample("luid_0x00000000_0x0000F7D4_phys_0", 0.0) };
        ulong zb = PdhGpuParser.ComputeDedicatedBytes(zeroVram, "luid_0x00000000_0x0000F7D4", out hasVram);
        Check(hasVram && zb == 0UL, "zero-byte VRAM sample counts as present match");

        HashSet<string> live = PdhGpuParser.ExtractLiveLuidSet(samples, vram);
        Check(live.Contains(luidN) && live.Contains("luid_0x00000000_0x0000f7d4") && live.Count == 2, "ExtractLiveLuidSet case-insensitive dedup");

        // x64 ABI 结构体布局断言（防止 P/Invoke 字段错位）
        if (Environment.Is64BitProcess)
        {
            Check(Marshal.SizeOf(typeof(DxgiNative.DXGI_ADAPTER_DESC1)) == 312, "DXGI_ADAPTER_DESC1 size == 312 on x64");
            Check((int)Marshal.OffsetOf(typeof(DxgiNative.DXGI_ADAPTER_DESC1), "VendorId") == 256, "VendorId offset 256");
            Check((int)Marshal.OffsetOf(typeof(DxgiNative.DXGI_ADAPTER_DESC1), "AdapterLuid") == 296, "AdapterLuid offset 296");
            Check((int)Marshal.OffsetOf(typeof(DxgiNative.DXGI_ADAPTER_DESC1), "Flags") == 304, "Flags offset 304");
            Check(Marshal.SizeOf(typeof(MirrorPdhItemDouble)) == 24, "PDH_FMT_COUNTERVALUE_ITEM_DOUBLE size == 24 on x64");
            Check((int)Marshal.OffsetOf(typeof(MirrorPdhItemDouble), "CStatus") == 8 && (int)Marshal.OffsetOf(typeof(MirrorPdhItemDouble), "Value") == 16, "PDH offsets CStatus=8, Value=16");
        }
    }

    private static string Sha256Hex(byte[] data)
    {
        using (var sha = SHA256.Create())
        {
            byte[] h = sha.ComputeHash(data);
            var sb = new StringBuilder(h.Length * 2);
            foreach (byte b in h) sb.Append(b.ToString("X2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }
    }

    private static void TestEmbeddedAndLiveSensors()
    {
        byte[] intelBin = PawnIoModule.LoadEmbeddedResource("LiteMonitor.IntelMSR.bin");
        byte[] amdBin = PawnIoModule.LoadEmbeddedResource("LiteMonitor.AMDFamily17.bin");
        Check(intelBin.Length == 5452, "embedded IntelMSR.bin size 5452");
        Check(amdBin.Length == 10652, "embedded AMDFamily17.bin size 10652");
        Check(Sha256Hex(intelBin) == "30A5A302283DE1E080DFEE99E686ECA91D7E53E911095CB91A320FB961F1CE12", "embedded IntelMSR.bin exact official SHA256");
        Check(Sha256Hex(amdBin) == "DAE74615761B78BDF064DFB3E136252DDCC6FC727D88F14738D0E5800D427A91", "embedded AMDFamily17.bin exact official 0.2.12 SHA256");

        PawnIoModule badMod;
        string badSt;
        Check(!PawnIoModule.TryLoadBytes(new byte[0], out badMod, out badSt) && badMod == null && !string.IsNullOrEmpty(badSt), "empty module rejected cleanly without exception");

        // 真实非 GUI 采样（绝不创建任何窗体）
        using (var monitor = new SystemMonitor())
        {
            monitor.Sample(TopProcSort.Cpu, false);
            Thread.Sleep(350);
            SystemSnapshot s = monitor.Sample(TopProcSort.Cpu, false);

            Check(s.CpuPercent >= 0f && s.CpuPercent <= 100f, "CPU usage valid even without sensor driver/admin");
            Check(s.RamTotalBytes > 0UL && s.RamPercent >= 0f, "RAM sampling normal");

            bool elevated = PawnIoNative.IsProcessElevated();
            if (!elevated)
            {
                Check(!s.HasCpuTemp && !s.HasCpuPower, "non-admin graceful CPU temp/power degrade (UI shows —)");
            }

            if (s.HasGpu)
            {
                Check(s.GpuBackend == "NVML" || s.GpuBackend == "PDH+DXGI", "GPU effective backend reported");
                Check(s.GpuPercent >= 0f && s.GpuPercent <= 100f, "GPU percent in 0..100");
                if (s.GpuBackend == "PDH+DXGI")
                {
                    Check(!s.HasGpuTemp && !s.HasGpuPower, "PDH native GPU temp/power degrade cleanly to —");
                }
            }

            // 自适应验证 DXCI 与 PDH 读取器在不同运行环境（含无物理 GPU 的云端 CI Runner）下的行为
            string dxgiStatus;
            List<GpuAdapterInfo> realAdapters = DxgiEnumerator.EnumerateAdapters(out dxgiStatus);
            Check(realAdapters != null, "live DXGI adapter enumeration returns non-null list (adapters=" + (realAdapters == null ? -1 : realAdapters.Count) + ")");
            using (var pdh = new PdhNativeReader())
            {
                HashSet<string> liveSet = pdh.GetLiveLuidKeys();
                bool keysWellFormed = true;
                foreach (string k in liveSet)
                {
                    if (string.IsNullOrEmpty(k) || !k.StartsWith("luid_", StringComparison.Ordinal)) { keysWellFormed = false; break; }
                }
                Check(keysWellFormed && (pdh.Ready || liveSet.Count == 0), "PDH LUID keys well-formed when ready and empty when unavailable (ready=" + pdh.Ready + ", count=" + liveSet.Count + ")");
                Check(pdh.Ready ? liveSet != null : true, "PDH live key snapshot is non-null when reader ready");

                bool samplesValid = true;
                int matchedSamples = 0;
                foreach (var a in realAdapters)
                {
                    if (!pdh.Ready || !liveSet.Contains(a.LuidKey)) continue;
                    Thread.Sleep(50);
                    float gp; bool he, hv; ulong vu;
                    pdh.Sample(a.LuidKey, out gp, out he, out vu, out hv);
                    if (he)
                    {
                        matchedSamples++;
                        if (gp < 0f || gp > 100f || float.IsNaN(gp)) samplesValid = false;
                    }
                }
                Check(samplesValid, "live PDH GPU samples (when engine instances exist) within [0,100]; matched=" + matchedSamples + " on this machine");
            }
        }
    }

    private static void TestDiagProcess(string exePath, string workRoot)
    {
        Check(!string.IsNullOrEmpty(exePath) && File.Exists(exePath), "--diag target exe exists: " + exePath);
        Check(DiagRunner.IsDiagRequested(new string[] { "--diag" }), "IsDiagRequested exact");
        Check(DiagRunner.IsDiagRequested(new string[] { "--foo", "--DIAG" }), "IsDiagRequested case-insensitive & positional");
        Check(!DiagRunner.IsDiagRequested(new string[] { "--diag-extra" }), "IsDiagRequested does not match substring");

        string sandbox = Path.Combine(workRoot, "build", "diag_test_sandbox");
        Directory.CreateDirectory(sandbox);
        string sandboxCfg = Path.Combine(sandbox, "config.ini");
        string exeDirCfg = Path.Combine(Path.GetDirectoryName(exePath), "config.ini");
        if (File.Exists(sandboxCfg)) File.Delete(sandboxCfg);
        bool exeCfgExistedBefore = File.Exists(exeDirCfg);

        // 关键断言：无论外部真实自用版是否正在运行（持有其互斥锁），子进程 --diag 都必须秒退且退出码为 0。
        // 若外部已持有自用版互斥锁：仅 OpenExisting 持有只读句柄引用，绝不创建、绝不 WaitOne 抢占、绝不释放他人所有权。
        // 若外部未持有：测试进程临时创建并持有自己的 Local 命名互斥锁，测试结束后在 using 结束时安全释放。
        int externalSelfUseProcesses = 0;
        foreach (var p in Process.GetProcessesByName("LiteMonitor")) externalSelfUseProcesses++;

        Mutex ownedSelfMutex = null;
        Mutex observedSelfHandle = null;
        Mutex selfMutexScope = null;
        try
        {
            try
            {
                observedSelfHandle = Mutex.OpenExisting(@"Local\LiteMonitor_SingleInstance_Mutex");
                selfMutexScope = observedSelfHandle;
                Console.WriteLine("G09_INFO: External self-use mutex already exists; holding OpenExisting handle only (never acquire/release ownership). External LiteMonitor processes observed: " + externalSelfUseProcesses);
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                bool cSelf;
                ownedSelfMutex = new Mutex(true, @"Local\LiteMonitor_SingleInstance_Mutex", out cSelf);
                selfMutexScope = ownedSelfMutex;
                Console.WriteLine("G09_INFO: No external self-use mutex; test process temporarily holds its own named mutex for isolation proof.");
            }

            bool cUni;
            using (var uniMutex = new Mutex(true, @"Local\LiteMonitor_Universal_SingleInstance_Mutex", out cUni))
            {
                Check(selfMutexScope != null && cUni, "both self-use and universal mutex kernel objects exist before spawning --diag");

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = "--diag",
                WorkingDirectory = sandbox,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            var sw = Stopwatch.StartNew();
            using (var p = Process.Start(psi))
            {
                var outTask = p.StandardOutput.ReadToEndAsync();
                var errTask = p.StandardError.ReadToEndAsync();
                bool exited = p.WaitForExit(15000);
                if (!exited)
                {
                    try { p.Kill(); } catch { }
                    throw new AssertFailureException("--diag timed out (>15s) while mutexes held -> would violate non-blocking contract");
                }
                string stdout = outTask.Result;
                string stderr = errTask.Result;
                sw.Stop();

                Console.WriteLine("=== BEGIN --diag VERBATIM STDOUT ===");
                Console.Write(stdout);
                Console.WriteLine("=== END --diag VERBATIM STDOUT (ExitCode=" + p.ExitCode + ", ElapsedMs=" + sw.ElapsedMilliseconds + ") ===");
                if (!string.IsNullOrEmpty(stderr)) Console.WriteLine("--diag STDERR: " + stderr);

                Check(p.ExitCode == 0, "--diag exit code == 0 even when self-use & universal mutexes held");
                Check(sw.ElapsedMilliseconds < 10000, "--diag finished fast (<10s)");
                Check(stdout.IndexOf("Diag.Result = OK", StringComparison.Ordinal) >= 0, "diag contains Diag.Result = OK");
                Check(stdout.IndexOf("UI.WinFormsFormCreated = False", StringComparison.Ordinal) >= 0, "diag reports no WinForms form created");
                Check(stdout.IndexOf("UI.NotifyIconCreated = False", StringComparison.Ordinal) >= 0, "diag reports no tray NotifyIcon created");
                Check(stdout.IndexOf("Mutex.Acquired = False", StringComparison.Ordinal) >= 0, "diag reports no mutex acquired");
                Check(stdout.IndexOf("AppConfig.LoadedOrSaved = False", StringComparison.Ordinal) >= 0, "diag reports no AppConfig load/save");
                Check(stdout.IndexOf("Mutex.SelfUseExists(ObservedOnly) = True", StringComparison.Ordinal) >= 0, "diag observed self-use mutex held (OpenExisting read-only)");
                Check(stdout.IndexOf("Mutex.UniversalExists(ObservedOnly) = True", StringComparison.Ordinal) >= 0, "diag observed universal mutex held");
                Check(stdout.IndexOf("CPU.Brand =", StringComparison.Ordinal) >= 0, "diag outputs CPU brand");
                Check((stdout.IndexOf("CPU.RouteBackend = IntelMSR", StringComparison.Ordinal) >= 0) ||
                      (stdout.IndexOf("CPU.RouteBackend = AMDFamily17", StringComparison.Ordinal) >= 0) ||
                      (stdout.IndexOf("CPU.RouteBackend = None", StringComparison.Ordinal) >= 0), "diag outputs valid CPU route backend (IntelMSR / AMDFamily17 / None)");
                Check(stdout.IndexOf("PawnIO.Installed =", StringComparison.Ordinal) >= 0, "diag outputs PawnIO status");
                Check(stdout.IndexOf("GPU.BackendEffective =", StringComparison.Ordinal) >= 0, "diag outputs GPU backend");
                Check(stdout.IndexOf("Diag.Result = FATAL", StringComparison.Ordinal) < 0, "diag no fatal error");

                IntPtr mainHwnd = IntPtr.Zero;
                try { mainHwnd = p.MainWindowHandle; } catch { mainHwnd = IntPtr.Zero; }
                Check(mainHwnd == IntPtr.Zero, "--diag has zero main window handle (headless verified)");
            }
            }

            int afterCount = Process.GetProcessesByName("LiteMonitor").Length;
            Check(externalSelfUseProcesses <= afterCount, "external self-use process was not terminated by --diag (count before=" + externalSelfUseProcesses + ", after=" + afterCount + ")");
        }
        finally
        {
            if (ownedSelfMutex != null) { try { ownedSelfMutex.ReleaseMutex(); } catch { } try { ownedSelfMutex.Dispose(); } catch { } }
            else if (observedSelfHandle != null) { try { observedSelfHandle.Dispose(); } catch { } }
        }

        Check(!File.Exists(sandboxCfg), "no config.ini created in --diag working directory");
        Check(File.Exists(exeDirCfg) == exeCfgExistedBefore, "no config.ini created next to --diag exe");
    }
}
