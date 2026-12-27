#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <sddl.h>
#include <stdio.h>
#include <string.h>
#include <stdlib.h>

struct AxisPoint3D {
    double x;
    double y;
    double z;
};

typedef bool  (__cdecl *FnKernelHook)(void* ctx, void* kernel, int eventType, long arg1, void* arg2);

typedef void* (__cdecl *FnGetNcKernel)();
typedef bool  (__thiscall *FnIsNcKernelIdle)(void* self);
typedef bool  (__thiscall *FnIsParseEngineIdle)(void* self);
typedef unsigned int (__thiscall *FnGetModestate)(void* self);
typedef void  (__thiscall *FnSetModestateMode)(void* self, unsigned int modeBits);
typedef bool  (__thiscall *FnLoadFile)(void* self, const char* path);
typedef bool  (__thiscall *FnRunGCode)(void* self, const char* gcode, int msnType);
typedef void  (__thiscall *FnStop)(void* self);
typedef bool  (__thiscall *FnPause)(void* self);
typedef bool  (__thiscall *FnContinue)(void* self);
typedef bool  (__thiscall *FnFeedRatePct)(void* self, double ratio);
typedef void  (__thiscall *FnSimulateInport)(void* self, unsigned __int64 clearMask, unsigned __int64 setMask);
typedef bool  (__thiscall *FnIsSimulating)(void* self);
typedef bool  (__thiscall *FnIsSimulationVersion)(void* self);
typedef bool  (__thiscall *FnSetWorkcoor)(void* self, int axisMask, AxisPoint3D* newWork, int wcsIndex);
typedef const char* (__thiscall *FnGetPortAlarmMessage)(void* self);
typedef bool  (__thiscall *FnSetNcKernelHook)(void* self, FnKernelHook fn, void* ctx);
typedef bool  (__thiscall *FnReleaseNcKernelHook)(void* self, FnKernelHook fn);

static FnGetNcKernel         g_GetNcKernel         = NULL;
static FnIsNcKernelIdle      g_IsNcKernelIdle      = NULL;
static FnIsParseEngineIdle   g_IsParseEngineIdle   = NULL;
static FnGetModestate        g_GetModestate        = NULL;
static FnSetModestateMode    g_SetModestateMode    = NULL;
static FnLoadFile            g_LoadFile            = NULL;
static FnRunGCode            g_RunGCode            = NULL;
static FnStop                g_Stop                = NULL;
static FnPause               g_Pause               = NULL;
static FnContinue            g_Continue            = NULL;
static FnFeedRatePct         g_FeedRatePct         = NULL;
static FnSimulateInport      g_SimulateInport      = NULL;
static FnIsSimulating        g_IsSimulating        = NULL;
static FnIsSimulationVersion g_IsSimulationVersion = NULL;
static FnSetWorkcoor         g_SetWorkcoor         = NULL;
static FnGetPortAlarmMessage g_GetPortAlarmMessage = NULL;
static FnSetNcKernelHook     g_SetNcKernelHook     = NULL;
static FnReleaseNcKernelHook g_ReleaseNcKernelHook = NULL;
static volatile LONG         g_StopServer          = 0;
static const size_t          MAX_CMD_BUF           = 524288;

// Kernel hook state
static bool          g_HookInstalled = false;
static volatile LONG g_HookEvents    = 0;
static volatile LONG g_LastHookEvent = 0;

// Track current simulated port masks (initialized from kernel polarity at first use)
static bool             g_SimMasksInit = false;
static unsigned __int64 g_SimClearMask = 0;
static unsigned __int64 g_SimSetMask   = 0;
static CRITICAL_SECTION g_SimLock;

struct PulseArgs {
    int port;
    int hitVal;
    int holdMs;
    int gapMs;
    int count;
};

static bool __cdecl MyKernelHook(void*, void*, int eventType, long, void*)
{
    InterlockedIncrement(&g_HookEvents);
    InterlockedExchange(&g_LastHookEvent, (LONG)eventType);
    return true;
}

static bool InitNcCoreExports()
{
    HMODULE hCore = GetModuleHandleA("NcCore.dll");
    if (!hCore) return false;
    g_GetNcKernel         = (FnGetNcKernel)GetProcAddress(hCore, "?GetNcKernel@@YAPAVCNcKernel@@XZ");
    g_IsNcKernelIdle      = (FnIsNcKernelIdle)GetProcAddress(hCore, "?IsNcKernelIdle@CNcKernel@@QAE_NXZ");
    g_IsParseEngineIdle   = (FnIsParseEngineIdle)GetProcAddress(hCore, "?IsParseEngineIdle@CNcKernel@@QAE_NXZ");
    g_GetModestate        = (FnGetModestate)GetProcAddress(hCore, "?GetModestate@CNcKernel@@QAE?AW4ms_t@@XZ");
    g_SetModestateMode    = (FnSetModestateMode)GetProcAddress(hCore, "?SetModestate_Mode@CNcKernel@@QAEXW4ms_t@@@Z");
    g_LoadFile            = (FnLoadFile)GetProcAddress(hCore, "?LoadFile@CNcKernel@@UAE_NPBD@Z");
    g_RunGCode            = (FnRunGCode)GetProcAddress(hCore, "?RunGCode@CNcKernel@@QAE_NPBDW4msn_t@@@Z");
    g_Stop                = (FnStop)GetProcAddress(hCore, "?Stop@CNcKernel@@UAEXXZ");
    g_Pause               = (FnPause)GetProcAddress(hCore, "?Pause@CNcKernel@@UAE_NXZ");
    g_Continue            = (FnContinue)GetProcAddress(hCore, "?Continue@CNcKernel@@UAE_NXZ");
    g_FeedRatePct         = (FnFeedRatePct)GetProcAddress(hCore, "?RunBypass_FeedRatePercent@CNcKernel@@QAE_NN@Z");
    g_SimulateInport      = (FnSimulateInport)GetProcAddress(hCore, "?SimulateInport@CNcKernel@@QAEX_K0@Z");
    g_IsSimulating        = (FnIsSimulating)GetProcAddress(hCore, "?IsSimulating@CNcKernel@@QAE_NXZ");
    g_IsSimulationVersion = (FnIsSimulationVersion)GetProcAddress(hCore, "?IsSimulationVersion@CNcKernel@@QAE_NXZ");
    g_SetWorkcoor         = (FnSetWorkcoor)GetProcAddress(hCore, "?SetWorkcoor@CNcKernel@@QAE_NHAAV?$CAxisPoint@N@@H@Z");
    g_GetPortAlarmMessage = (FnGetPortAlarmMessage)GetProcAddress(hCore, "?GetPortAlarmMessage@CNcKernel@@QAEPBDXZ");
    g_SetNcKernelHook     = (FnSetNcKernelHook)GetProcAddress(hCore, "?SetNcKernelHook@CNcKernel@@QAE_NP6A_NPAXPAV1@W4hookevent_t@@J0@Z0@Z");
    g_ReleaseNcKernelHook = (FnReleaseNcKernelHook)GetProcAddress(hCore, "?ReleaseNcKernelHook@CNcKernel@@QAE_NP6A_NPAXPAV1@W4hookevent_t@@J0@Z@Z");
    return (g_GetNcKernel != NULL && g_IsNcKernelIdle != NULL && g_LoadFile != NULL && g_RunGCode != NULL);
}

static void SehTryInstallHook()
{
    if (g_HookInstalled || !g_GetNcKernel || !g_SetNcKernelHook) return;
    __try {
        void* k = g_GetNcKernel();
        if (k) {
            g_HookInstalled = g_SetNcKernelHook(k, MyKernelHook, NULL);
        }
    } __except (EXCEPTION_EXECUTE_HANDLER) {
    }
}

static void SehTryRemoveHook()
{
    if (!g_HookInstalled || !g_GetNcKernel || !g_ReleaseNcKernelHook) return;
    __try {
        void* k = g_GetNcKernel();
        if (k) {
            g_ReleaseNcKernelHook(k, MyKernelHook);
        }
        g_HookInstalled = false;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
    }
}

static int SehSetWorkcoor(int axisMask, double x, double y, double z)
{
    __try {
        if (!g_GetNcKernel || !g_SetWorkcoor) return -1;
        void* k = g_GetNcKernel();
        if (!k) return -2;
        if (g_IsNcKernelIdle && !g_IsNcKernelIdle(k)) return -3; // BUSY
        AxisPoint3D pt;
        pt.x = x; pt.y = y; pt.z = z;
        return g_SetWorkcoor(k, axisMask, &pt, -1) ? 1 : 0;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return -4;
    }
}

static int SehGetAlarmUtf8(char* outUtf8, int outMax)
{
    outUtf8[0] = '\0';
    __try {
        if (!g_GetNcKernel || !g_GetPortAlarmMessage) return -1;
        void* k = g_GetNcKernel();
        if (!k) return -2;
        const char* raw = g_GetPortAlarmMessage(k);
        if (!raw || raw[0] == '\0') return 0;

        wchar_t wbuf[256];
        int wn = MultiByteToWideChar(936 /* GBK/CP936 */, 0, raw, -1, wbuf, 255);
        if (wn <= 0) {
            wn = MultiByteToWideChar(CP_ACP, 0, raw, -1, wbuf, 255);
        }
        if (wn > 0) {
            int bn = WideCharToMultiByte(CP_UTF8, 0, wbuf, -1, outUtf8, outMax - 1, NULL, NULL);
            outUtf8[outMax - 1] = '\0';
            if (bn <= 0) return -3;
            // Security invariant: strip ASCII control chars (incl. CR/LF) from protocol response
            for (int i = 0; outUtf8[i] != '\0'; i++) {
                unsigned char c = (unsigned char)outUtf8[i];
                if (c < 32 || c == 127) outUtf8[i] = ' ';
            }
            return 1;
        }
        return 0;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return -4;
    }
}

static unsigned __int64 SehReadPolarity(void* k)
{
    __try {
        if (!k) return 0ULL;
        return *(const unsigned __int64*)((const unsigned char*)k + 0xAA0);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return 0ULL;
    }
}

static int SehPing(int* outHasKernel, int* outIdle, int* outSimu, int* outSimVer, unsigned int* outMs, int* outParseIdle)
{
    *outHasKernel = 0;
    *outIdle = 0;
    *outSimu = 0;
    *outSimVer = 0;
    *outMs = 0;
    *outParseIdle = 1;
    __try {
        if (!g_GetNcKernel) return -1;
        void* k = g_GetNcKernel();
        if (!k) return 0;
        *outHasKernel = 1;
        int kIdle = 1;
        if (g_IsNcKernelIdle) {
            kIdle = g_IsNcKernelIdle(k) ? 1 : 0;
        }
        int pIdle = 1;
        if (g_IsParseEngineIdle) {
            pIdle = g_IsParseEngineIdle(k) ? 1 : 0;
        }
        *outParseIdle = pIdle;
        *outIdle = (kIdle && pIdle) ? 1 : 0;
        if (g_GetModestate) {
            *outMs = g_GetModestate(k);
        }
        if (g_IsSimulating) {
            *outSimu = g_IsSimulating(k) ? 1 : 0;
        }
        if (g_IsSimulationVersion) {
            *outSimVer = g_IsSimulationVersion(k) ? 1 : 0;
        }
        return 1;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return -2;
    }
}

static int SehSetSimPort(int port, int val)
{
    if (port < 0 || port > 63) return -5;
    bool locked = false;
    __try {
        if (!g_GetNcKernel || !g_SimulateInport) return -1;
        void* k = g_GetNcKernel();
        if (!k) return -2;

        EnterCriticalSection(&g_SimLock);
        locked = true;
        if (!g_SimMasksInit) {
            unsigned __int64 pol = SehReadPolarity(k);
            // Match Ncui.dll 10007360 initialization so other ports stay idle
            g_SimClearMask = ~pol;
            g_SimSetMask   = pol;
            g_SimMasksInit = true;
        }
        unsigned __int64 bit = (1ULL << port);
        if (val) {
            g_SimClearMask &= ~bit;
            g_SimSetMask   |= bit;
        } else {
            g_SimSetMask   &= ~bit;
            g_SimClearMask |= bit;
        }
        g_SimulateInport(k, g_SimClearMask, g_SimSetMask);
        locked = false;
        LeaveCriticalSection(&g_SimLock);
        return 1;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        if (locked) LeaveCriticalSection(&g_SimLock);
        return -4;
    }
}

static int SehResetSimPorts(bool toPolarity)
{
    bool locked = false;
    __try {
        if (!g_GetNcKernel || !g_SimulateInport) return -1;
        void* k = g_GetNcKernel();
        if (!k) return -2;

        EnterCriticalSection(&g_SimLock);
        locked = true;
        if (toPolarity) {
            unsigned __int64 pol = SehReadPolarity(k);
            g_SimClearMask = ~pol;
            g_SimSetMask   = pol;
        } else {
            g_SimClearMask = 0ULL;
            g_SimSetMask   = 0ULL;
        }
        g_SimMasksInit = toPolarity;
        g_SimulateInport(k, g_SimClearMask, g_SimSetMask);
        locked = false;
        LeaveCriticalSection(&g_SimLock);
        return 1;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        if (locked) LeaveCriticalSection(&g_SimLock);
        return -4;
    }
}

static DWORD WINAPI PulseThread(LPVOID param)
{
    PulseArgs* args = (PulseArgs*)param;
    if (!args) return 0;
    int port   = args->port;
    int hitVal = args->hitVal ? 1 : 0;
    int relVal = hitVal ? 0 : 1;
    int holdMs = args->holdMs;
    int gapMs  = args->gapMs;
    int count  = args->count;
    HeapFree(GetProcessHeap(), 0, args);

    if (holdMs < 20) holdMs = 20;
    if (holdMs > 10000) holdMs = 10000;
    if (gapMs < 50) gapMs = 50;
    if (gapMs > 10000) gapMs = 10000;
    if (count < 1) count = 1;
    if (count > 5) count = 5;

    for (int i = 0; i < count && !g_StopServer; i++) {
        SehSetSimPort(port, hitVal);
        Sleep(holdMs);
        SehSetSimPort(port, relVal);
        if (i + 1 < count) Sleep(gapMs);
    }
    return 0;
}

static int SehLoadFile(const char* path)
{
    __try {
        if (!g_GetNcKernel || !g_LoadFile) return -1;
        void* k = g_GetNcKernel();
        if (!k) return -2;
        if (g_IsNcKernelIdle && !g_IsNcKernelIdle(k)) return -3; // BUSY
        return g_LoadFile(k, path) ? 1 : 0;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return -4;
    }
}

static int SehRunGCode(const char* gcode, unsigned int* outMs, int* outParseIdle)
{
    *outMs = 0;
    *outParseIdle = 1;
    __try {
        if (!g_GetNcKernel || !g_RunGCode) return -1;
        void* k = g_GetNcKernel();
        if (!k) return -2;

        // Wait up to 400ms if kernel or parse engine is still finishing previous move
        for (int i = 0; i < 10; i++) {
            bool kIdle = (!g_IsNcKernelIdle) || g_IsNcKernelIdle(k);
            bool pIdle = (!g_IsParseEngineIdle) || g_IsParseEngineIdle(k);
            *outParseIdle = pIdle ? 1 : 0;
            if (kIdle && pIdle) break;
            Sleep(40);
        }

        if (g_GetModestate) {
            *outMs = g_GetModestate(k);
            // Auto-exit BKREF/disallowed mode 0x0300 -> Auto mode 0x0200 (0x0201 = Auto+Idle)
            if (((*outMs) & 0xFF00u) == 0x0300u && g_SetModestateMode) {
                g_SetModestateMode(k, 0x0200u);
                Sleep(80);
                *outMs = g_GetModestate(k);
            }
        }
        if (g_IsNcKernelIdle && !g_IsNcKernelIdle(k)) return -3; // BUSY
        if (g_IsParseEngineIdle && !g_IsParseEngineIdle(k)) { *outParseIdle = 0; return -3; } // PARSE BUSY
        return g_RunGCode(k, gcode, 0) ? 1 : 0;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return -4;
    }
}

static int SehStop()
{
    __try {
        if (!g_GetNcKernel || !g_Stop) return -1;
        void* k = g_GetNcKernel();
        if (!k) return -2;
        g_Stop(k);
        return 1;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return -4;
    }
}

static int SehPause()
{
    __try {
        if (!g_GetNcKernel || !g_Pause) return -1;
        void* k = g_GetNcKernel();
        if (!k) return -2;
        return g_Pause(k) ? 1 : 0;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return -4;
    }
}

static int SehResume()
{
    __try {
        if (!g_GetNcKernel || !g_Continue) return -1;
        void* k = g_GetNcKernel();
        if (!k) return -2;
        return g_Continue(k) ? 1 : 0;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return -4;
    }
}

static int SehSetFeedOvr(int pct)
{
    if (pct < 5) pct = 5;
    if (pct > 150) pct = 150;
    __try {
        if (!g_GetNcKernel || !g_FeedRatePct) return -1;
        void* k = g_GetNcKernel();
        if (!k) return -2;
        return g_FeedRatePct(k, (double)pct / 100.0) ? 1 : 0;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return -4;
    }
}

static int SehReadState(char* resp, size_t respSize)
{
    __try {
        if (!g_GetNcKernel) return -1;
        void* k = g_GetNcKernel();
        if (!k) return -2;

        int kIdle = (!g_IsNcKernelIdle || g_IsNcKernelIdle(k)) ? 1 : 0;
        int pIdle = (!g_IsParseEngineIdle || g_IsParseEngineIdle(k)) ? 1 : 0;
        int idle = (kIdle && pIdle) ? 1 : 0;
        unsigned int ms = g_GetModestate ? g_GetModestate(k) : 0;
        int simu = (g_IsSimulating && g_IsSimulating(k)) ? 1 : 0;
        int simVer = (g_IsSimulationVersion && g_IsSimulationVersion(k)) ? 1 : 0;

        const unsigned char* p = (const unsigned char*)k;
        int wcs = *(const int*)(p + 0x6EC);
        if (wcs < 0 || wcs > 5) wcs = 0;

        AxisPoint3D mc = *(const AxisPoint3D*)(p + 0x5F8);
        AxisPoint3D wo = *(const AxisPoint3D*)(p + 0xAD0 + wcs * 24);
        double wx = mc.x - wo.x;
        double wy = mc.y - wo.y;
        double wz = mc.z - wo.z;

        double rawFeed = *(const double*)(p + 0x5C0);
        double feedMmMin = rawFeed * 60.0;
        unsigned __int64 inRaw = *(const unsigned __int64*)(p + 0x658);
        unsigned __int64 pol = *(const unsigned __int64*)(p + 0xAA0);
        unsigned __int64 outMask = *(const unsigned __int64*)(p + 0x660);
        int refMask = (p[0x654] ? 1 : 0) | (p[0x655] ? 2 : 0) | (p[0x656] ? 4 : 0);

        _snprintf_s(resp, respSize, _TRUNCATE,
            "OK STATE IDLE=%d PARSE=%d MS=%04X SIMU=%d SIMVER=%d WCS=%d WX=%.4f WY=%.4f WZ=%.4f MX=%.4f MY=%.4f MZ=%.4f FEED=%.1f INRAW=%016I64X POL=%016I64X OUT=%016I64X REF=%d\n",
            idle, pIdle, ms, simu, simVer, wcs, wx, wy, wz, mc.x, mc.y, mc.z, feedMmMin, inRaw, pol, outMask, refMask);
        return 1;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return -4;
    }
}

static bool DecodeEscaped(const char* src, char* dst, size_t dstMax)
{
    size_t i = 0, j = 0;
    while (src[i] != '\0') {
        if (j + 3 >= dstMax) {
            dst[j] = '\0';
            return false;
        }
        if (src[i] == '\\' && src[i + 1] == 'n') {
            dst[j++] = '\r';
            dst[j++] = '\n';
            i += 2;
        } else if (src[i] == '\\' && src[i + 1] == '\\') {
            dst[j++] = '\\';
            i += 2;
        } else {
            dst[j++] = src[i++];
        }
    }
    dst[j] = '\0';
    return true;
}

static void HandleCommand(const char* cmd, char* resp, size_t respSize)
{
    if (!g_GetNcKernel) {
        InitNcCoreExports();
    }

    if (strcmp(cmd, "PING") == 0) {
        SehTryInstallHook();
        int hk = 0, idle = 0, simu = 0, simVer = 0, parseIdle = 1;
        unsigned int ms = 0;
        int rc = SehPing(&hk, &idle, &simu, &simVer, &ms, &parseIdle);
        if (rc >= 0) {
            _snprintf_s(resp, respSize, _TRUNCATE,
                "OK PONG KERNEL=%d IDLE=%d SIMU=%d SIMVER=%d SIMIO=%d HOOK=%d EVT=%ld LAST=%ld WCS=%d MS=%04X PARSE=%d\n",
                hk, idle, simu, simVer,
                (g_SimulateInport != NULL ? 1 : 0),
                (g_HookInstalled ? 1 : 0),
                g_HookEvents,
                g_LastHookEvent,
                (g_SetWorkcoor != NULL ? 1 : 0),
                ms, parseIdle);
        } else {
            _snprintf_s(resp, respSize, _TRUNCATE, "ERR NO_NCCORE (%d)\n", rc);
        }
        return;
    }

    if (strncmp(cmd, "SETWORK ", 8) == 0) {
        int mask = 0;
        double x = 0.0, y = 0.0, z = 0.0;
        if (sscanf_s(cmd + 8, "%d %lf %lf %lf", &mask, &x, &y, &z) != 4) {
            _snprintf_s(resp, respSize, _TRUNCATE, "ERR BAD_ARGS\n");
            return;
        }
        int rc = SehSetWorkcoor(mask, x, y, z);
        if (rc == 1) _snprintf_s(resp, respSize, _TRUNCATE, "OK SETWORK\n");
        else if (rc == -3) _snprintf_s(resp, respSize, _TRUNCATE, "ERR BUSY\n");
        else _snprintf_s(resp, respSize, _TRUNCATE, "ERR SETWORK_FAIL (%d)\n", rc);
        return;
    }

    if (strcmp(cmd, "ALARM") == 0) {
        char utf8Msg[1024];
        int rc = SehGetAlarmUtf8(utf8Msg, sizeof(utf8Msg));
        if (rc == 1) _snprintf_s(resp, respSize, _TRUNCATE, "OK ALARM %s\n", utf8Msg);
        else if (rc == 0) _snprintf_s(resp, respSize, _TRUNCATE, "OK NONE\n");
        else _snprintf_s(resp, respSize, _TRUNCATE, "ERR ALARM_FAIL (%d)\n", rc);
        return;
    }

    if (strncmp(cmd, "SIMIO ", 6) == 0) {
        int port = 0, val = 0;
        if (sscanf_s(cmd + 6, "%d %d", &port, &val) != 2) {
            _snprintf_s(resp, respSize, _TRUNCATE, "ERR BAD_ARGS\n");
            return;
        }
        int rc = SehSetSimPort(port, val ? 1 : 0);
        if (rc == 1) _snprintf_s(resp, respSize, _TRUNCATE, "OK SIMIO PORT=%d VAL=%d\n", port, val ? 1 : 0);
        else _snprintf_s(resp, respSize, _TRUNCATE, "ERR SIMIO_FAIL (%d)\n", rc);
        return;
    }

    if (strncmp(cmd, "SIMPULSE ", 9) == 0) {
        int port = 0, hitVal = 1, holdMs = 300, count = 1, gapMs = 800;
        int n = sscanf_s(cmd + 9, "%d %d %d %d %d", &port, &hitVal, &holdMs, &count, &gapMs);
        if (n < 3) {
            _snprintf_s(resp, respSize, _TRUNCATE, "ERR BAD_ARGS\n");
            return;
        }
        PulseArgs* args = (PulseArgs*)HeapAlloc(GetProcessHeap(), 0, sizeof(PulseArgs));
        if (!args) {
            _snprintf_s(resp, respSize, _TRUNCATE, "ERR OOM\n");
            return;
        }
        args->port = port;
        args->hitVal = hitVal ? 1 : 0;
        args->holdMs = holdMs;
        args->count = (n >= 4) ? count : 1;
        args->gapMs = (n >= 5) ? gapMs : 800;
        HANDLE hTh = CreateThread(NULL, 0, PulseThread, args, 0, NULL);
        if (hTh) {
            CloseHandle(hTh);
            _snprintf_s(resp, respSize, _TRUNCATE, "OK SIMPULSE\n");
        } else {
            HeapFree(GetProcessHeap(), 0, args);
            _snprintf_s(resp, respSize, _TRUNCATE, "ERR THREAD_FAIL\n");
        }
        return;
    }

    if (strcmp(cmd, "SIMRESET") == 0) {
        int rc = SehResetSimPorts(true);
        if (rc == 1) _snprintf_s(resp, respSize, _TRUNCATE, "OK SIMRESET\n");
        else _snprintf_s(resp, respSize, _TRUNCATE, "ERR SIMRESET_FAIL (%d)\n", rc);
        return;
    }

    if (strcmp(cmd, "SIMOFF") == 0) {
        int rc = SehResetSimPorts(false);
        if (rc == 1) _snprintf_s(resp, respSize, _TRUNCATE, "OK SIMOFF\n");
        else _snprintf_s(resp, respSize, _TRUNCATE, "ERR SIMOFF_FAIL (%d)\n", rc);
        return;
    }

    if (strncmp(cmd, "LOAD ", 5) == 0) {
        const char* path = cmd + 5;
        size_t plen = strlen(path);
        // Security invariant: reject empty, UNC, or oversized paths in LOAD
        if (plen == 0 || plen >= MAX_PATH ||
            (plen >= 2 && ((path[0] == '\\' && path[1] == '\\') || (path[0] == '/' && path[1] == '/')))) {
            _snprintf_s(resp, respSize, _TRUNCATE, "ERR BAD_PATH\n");
            return;
        }
        int rc = SehLoadFile(path);
        if (rc == 1) _snprintf_s(resp, respSize, _TRUNCATE, "OK LOADED\n");
        else if (rc == -3) _snprintf_s(resp, respSize, _TRUNCATE, "ERR BUSY\n");
        else _snprintf_s(resp, respSize, _TRUNCATE, "ERR LOAD_FAIL (%d)\n", rc);
        return;
    }

    if (strncmp(cmd, "RUN ", 4) == 0) {
        char* gcodeBuf = (char*)HeapAlloc(GetProcessHeap(), 0, MAX_CMD_BUF);
        if (!gcodeBuf) {
            _snprintf_s(resp, respSize, _TRUNCATE, "ERR OOM\n");
            return;
        }
        if (!DecodeEscaped(cmd + 4, gcodeBuf, MAX_CMD_BUF)) {
            HeapFree(GetProcessHeap(), 0, gcodeBuf);
            _snprintf_s(resp, respSize, _TRUNCATE, "ERR TOO_LARGE\n");
            return;
        }
        unsigned int ms = 0;
        int parseIdle = 1;
        int rc = SehRunGCode(gcodeBuf, &ms, &parseIdle);
        HeapFree(GetProcessHeap(), 0, gcodeBuf);
        if (rc == 1) _snprintf_s(resp, respSize, _TRUNCATE, "OK STARTED\n");
        else if (rc == -3) _snprintf_s(resp, respSize, _TRUNCATE, "ERR BUSY MS=%04X PARSE=%d\n", ms, parseIdle);
        else _snprintf_s(resp, respSize, _TRUNCATE, "ERR RUN_FAIL (%d) MS=%04X PARSE=%d\n", rc, ms, parseIdle);
        return;
    }

    if (strcmp(cmd, "STATE") == 0) {
        SehTryInstallHook();
        int rc = SehReadState(resp, respSize);
        if (rc != 1) {
            _snprintf_s(resp, respSize, _TRUNCATE, "ERR STATE_FAIL (%d)\n", rc);
        }
        return;
    }

    if (strcmp(cmd, "PAUSE") == 0) {
        int rc = SehPause();
        if (rc == 1) _snprintf_s(resp, respSize, _TRUNCATE, "OK PAUSED\n");
        else _snprintf_s(resp, respSize, _TRUNCATE, "ERR PAUSE_FAIL (%d)\n", rc);
        return;
    }

    if (strcmp(cmd, "RESUME") == 0) {
        int rc = SehResume();
        if (rc == 1) _snprintf_s(resp, respSize, _TRUNCATE, "OK RESUMED\n");
        else _snprintf_s(resp, respSize, _TRUNCATE, "ERR RESUME_FAIL (%d)\n", rc);
        return;
    }

    if (strncmp(cmd, "FEEDOVR ", 8) == 0) {
        int pct = 100;
        if (sscanf_s(cmd + 8, "%d", &pct) != 1) {
            _snprintf_s(resp, respSize, _TRUNCATE, "ERR BAD_ARGS\n");
            return;
        }
        int rc = SehSetFeedOvr(pct);
        if (rc == 1) _snprintf_s(resp, respSize, _TRUNCATE, "OK FEEDOVR\n");
        else _snprintf_s(resp, respSize, _TRUNCATE, "ERR FEEDOVR_FAIL (%d)\n", rc);
        return;
    }

    if (strcmp(cmd, "STOP") == 0) {
        int rc = SehStop();
        if (rc == 1) _snprintf_s(resp, respSize, _TRUNCATE, "OK STOPPED\n");
        else _snprintf_s(resp, respSize, _TRUNCATE, "ERR STOP_FAIL (%d)\n", rc);
        return;
    }

    _snprintf_s(resp, respSize, _TRUNCATE, "ERR UNKNOWN_CMD\n");
}

static bool BuildPipeSecurityAttributes(SECURITY_ATTRIBUTES* sa, PSECURITY_DESCRIPTOR* outSd)
{
    sa->nLength = sizeof(SECURITY_ATTRIBUTES);
    sa->lpSecurityDescriptor = NULL;
    sa->bInheritHandle = FALSE;
    *outSd = NULL;

    char sddl[256] = "D:(A;;GA;;;SY)(A;;GA;;;BA)(A;;GA;;;CO)";
    HANDLE hTok = NULL;
    if (OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &hTok)) {
        BYTE tokBuf[256];
        DWORD retLen = 0;
        if (GetTokenInformation(hTok, TokenUser, tokBuf, sizeof(tokBuf), &retLen)) {
            LPSTR sidStr = NULL;
            if (ConvertSidToStringSidA(((TOKEN_USER*)tokBuf)->User.Sid, &sidStr) && sidStr) {
                _snprintf_s(sddl, sizeof(sddl), _TRUNCATE,
                    "D:(A;;GA;;;SY)(A;;GA;;;BA)(A;;GA;;;%s)", sidStr);
                LocalFree(sidStr);
            }
        }
        CloseHandle(hTok);
    }
    if (!ConvertStringSecurityDescriptorToSecurityDescriptorA(sddl, SDDL_REVISION_1, outSd, NULL)) {
        return false;
    }
    sa->lpSecurityDescriptor = *outSd;
    return true;
}

static DWORD WINAPI BridgeThread(LPVOID)
{
    InitNcCoreExports();

    SECURITY_ATTRIBUTES sa;
    PSECURITY_DESCRIPTOR pPipeSd = NULL;
    if (!BuildPipeSecurityAttributes(&sa, &pPipeSd)) return 1;

    char* cmdBuf = (char*)HeapAlloc(GetProcessHeap(), 0, MAX_CMD_BUF);
    char respBuf[1024];
    if (!cmdBuf) {
        LocalFree(pPipeSd);
        return 1;
    }

    HANDLE hPipe = INVALID_HANDLE_VALUE;
    while (!g_StopServer) {
        if (hPipe == INVALID_HANDLE_VALUE) {
            hPipe = CreateNamedPipeA(
                "\\\\.\\pipe\\NcStudioProbeBridge",
                PIPE_ACCESS_DUPLEX,
                PIPE_TYPE_BYTE | PIPE_READMODE_BYTE | PIPE_WAIT | PIPE_REJECT_REMOTE_CLIENTS,
                4, 4096, 65536, 0, &sa
            );
            if (hPipe == INVALID_HANDLE_VALUE) {
                Sleep(300);
                continue;
            }
        }

        BOOL connected = ConnectNamedPipe(hPipe, NULL) ? TRUE : (GetLastError() == ERROR_PIPE_CONNECTED);
        if (connected) {
            DWORD total = 0;
            DWORD bytesRead = 0;
            bool foundNewline = false;
            while (total + 1 < MAX_CMD_BUF) {
                if (!ReadFile(hPipe, cmdBuf + total, (DWORD)(MAX_CMD_BUF - 1 - total), &bytesRead, NULL) || bytesRead == 0) {
                    break;
                }
                total += bytesRead;
                if (memchr(cmdBuf, '\n', total) != NULL) {
                    foundNewline = true;
                    break;
                }
            }
            if (!foundNewline && total + 1 >= MAX_CMD_BUF) {
                const char* err = "ERR TOO_LARGE\n";
                DWORD written = 0;
                WriteFile(hPipe, err, (DWORD)strlen(err), &written, NULL);
                FlushFileBuffers(hPipe);
                DisconnectNamedPipe(hPipe);
                continue;
            }
            cmdBuf[total] = '\0';
            while (total > 0 && (cmdBuf[total - 1] == '\n' || cmdBuf[total - 1] == '\r')) {
                cmdBuf[--total] = '\0';
            }

            if (total > 0) {
                HandleCommand(cmdBuf, respBuf, sizeof(respBuf));
                DWORD written = 0;
                WriteFile(hPipe, respBuf, (DWORD)strlen(respBuf), &written, NULL);
                FlushFileBuffers(hPipe);
            }
            DisconnectNamedPipe(hPipe);
        } else {
            CloseHandle(hPipe);
            hPipe = INVALID_HANDLE_VALUE;
            Sleep(50);
        }
    }

    if (hPipe != INVALID_HANDLE_VALUE) CloseHandle(hPipe);
    HeapFree(GetProcessHeap(), 0, cmdBuf);
    LocalFree(pPipeSd);
    return 0;
}

BOOL APIENTRY DllMain(HMODULE hModule, DWORD ul_reason_for_call, LPVOID)
{
    if (ul_reason_for_call == DLL_PROCESS_ATTACH) {
        InitializeCriticalSection(&g_SimLock);
        DisableThreadLibraryCalls(hModule);
        HANDLE hTh = CreateThread(NULL, 0, BridgeThread, NULL, 0, NULL);
        if (hTh) CloseHandle(hTh);
    } else if (ul_reason_for_call == DLL_PROCESS_DETACH) {
        InterlockedExchange(&g_StopServer, 1);
        SehTryRemoveHook();
    }
    return TRUE;
}
