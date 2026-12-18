#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <string.h>
#include <stdlib.h>

typedef void* (__cdecl *FnGetNcKernel)();
typedef bool  (__thiscall *FnIsNcKernelIdle)(void* self);
typedef bool  (__thiscall *FnLoadFile)(void* self, const char* path);
typedef bool  (__thiscall *FnRunGCode)(void* self, const char* gcode, int msnType);
typedef void  (__thiscall *FnStop)(void* self);

static FnGetNcKernel    g_GetNcKernel    = NULL;
static FnIsNcKernelIdle g_IsNcKernelIdle = NULL;
static FnLoadFile       g_LoadFile       = NULL;
static FnRunGCode       g_RunGCode       = NULL;
static FnStop           g_Stop           = NULL;
static volatile LONG    g_StopServer     = 0;

static bool InitNcCoreExports()
{
    HMODULE hCore = GetModuleHandleA("NcCore.dll");
    if (!hCore) return false;
    g_GetNcKernel    = (FnGetNcKernel)GetProcAddress(hCore, "?GetNcKernel@@YAPAVCNcKernel@@XZ");
    g_IsNcKernelIdle = (FnIsNcKernelIdle)GetProcAddress(hCore, "?IsNcKernelIdle@CNcKernel@@QAE_NXZ");
    g_LoadFile       = (FnLoadFile)GetProcAddress(hCore, "?LoadFile@CNcKernel@@UAE_NPBD@Z");
    g_RunGCode       = (FnRunGCode)GetProcAddress(hCore, "?RunGCode@CNcKernel@@QAE_NPBDW4msn_t@@@Z");
    g_Stop           = (FnStop)GetProcAddress(hCore, "?Stop@CNcKernel@@UAEXXZ");
    return (g_GetNcKernel != NULL && g_IsNcKernelIdle != NULL && g_LoadFile != NULL && g_RunGCode != NULL);
}

static int SehPing(int* outHasKernel, int* outIdle)
{
    *outHasKernel = 0;
    *outIdle = 0;
    __try {
        if (!g_GetNcKernel) return -1;
        void* k = g_GetNcKernel();
        if (!k) return 0;
        *outHasKernel = 1;
        if (g_IsNcKernelIdle) {
            *outIdle = g_IsNcKernelIdle(k) ? 1 : 0;
        }
        return 1;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return -2;
    }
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

static int SehRunGCode(const char* gcode)
{
    __try {
        if (!g_GetNcKernel || !g_RunGCode) return -1;
        void* k = g_GetNcKernel();
        if (!k) return -2;
        if (g_IsNcKernelIdle && !g_IsNcKernelIdle(k)) return -3; // BUSY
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

static void DecodeEscaped(const char* src, char* dst, size_t dstMax)
{
    size_t i = 0, j = 0;
    while (src[i] != '\0' && j + 3 < dstMax) {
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
}

static void HandleCommand(const char* cmd, char* resp, size_t respSize)
{
    if (!g_GetNcKernel) {
        InitNcCoreExports();
    }

    if (strcmp(cmd, "PING") == 0) {
        int hk = 0, idle = 0;
        int rc = SehPing(&hk, &idle);
        if (rc >= 0) {
            _snprintf_s(resp, respSize, _TRUNCATE, "OK PONG KERNEL=%d IDLE=%d\n", hk, idle);
        } else {
            _snprintf_s(resp, respSize, _TRUNCATE, "ERR NO_NCCORE (%d)\n", rc);
        }
        return;
    }

    if (strncmp(cmd, "LOAD ", 5) == 0) {
        const char* path = cmd + 5;
        int rc = SehLoadFile(path);
        if (rc == 1) _snprintf_s(resp, respSize, _TRUNCATE, "OK LOADED\n");
        else if (rc == -3) _snprintf_s(resp, respSize, _TRUNCATE, "ERR BUSY\n");
        else _snprintf_s(resp, respSize, _TRUNCATE, "ERR LOAD_FAIL (%d)\n", rc);
        return;
    }

    if (strncmp(cmd, "RUN ", 4) == 0) {
        char* gcodeBuf = (char*)HeapAlloc(GetProcessHeap(), 0, 65536);
        if (!gcodeBuf) {
            _snprintf_s(resp, respSize, _TRUNCATE, "ERR OOM\n");
            return;
        }
        DecodeEscaped(cmd + 4, gcodeBuf, 65536);
        int rc = SehRunGCode(gcodeBuf);
        HeapFree(GetProcessHeap(), 0, gcodeBuf);
        if (rc == 1) _snprintf_s(resp, respSize, _TRUNCATE, "OK STARTED\n");
        else if (rc == -3) _snprintf_s(resp, respSize, _TRUNCATE, "ERR BUSY\n");
        else _snprintf_s(resp, respSize, _TRUNCATE, "ERR RUN_FAIL (%d)\n", rc);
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

static DWORD WINAPI BridgeThread(LPVOID)
{
    InitNcCoreExports();

    char* cmdBuf = (char*)HeapAlloc(GetProcessHeap(), 0, 65536);
    char respBuf[512];
    if (!cmdBuf) return 1;

    while (!g_StopServer) {
        HANDLE hPipe = CreateNamedPipeA(
            "\\\\.\\pipe\\NcStudioProbeBridge",
            PIPE_ACCESS_DUPLEX,
            PIPE_TYPE_BYTE | PIPE_READMODE_BYTE | PIPE_WAIT,
            4, 4096, 65536, 0, NULL
        );
        if (hPipe == INVALID_HANDLE_VALUE) {
            Sleep(500);
            continue;
        }

        BOOL connected = ConnectNamedPipe(hPipe, NULL) ? TRUE : (GetLastError() == ERROR_PIPE_CONNECTED);
        if (connected) {
            DWORD total = 0;
            DWORD bytesRead = 0;
            while (total + 1 < 65536) {
                if (!ReadFile(hPipe, cmdBuf + total, 65535 - total, &bytesRead, NULL) || bytesRead == 0) {
                    break;
                }
                total += bytesRead;
                if (memchr(cmdBuf, '\n', total) != NULL) break;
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
        }
        DisconnectNamedPipe(hPipe);
        CloseHandle(hPipe);
    }

    HeapFree(GetProcessHeap(), 0, cmdBuf);
    return 0;
}

BOOL APIENTRY DllMain(HMODULE hModule, DWORD ul_reason_for_call, LPVOID)
{
    if (ul_reason_for_call == DLL_PROCESS_ATTACH) {
        DisableThreadLibraryCalls(hModule);
        HANDLE hTh = CreateThread(NULL, 0, BridgeThread, NULL, 0, NULL);
        if (hTh) CloseHandle(hTh);
    } else if (ul_reason_for_call == DLL_PROCESS_DETACH) {
        InterlockedExchange(&g_StopServer, 1);
    }
    return TRUE;
}
