// Read-only native debugger for an isolated diagnostic client. Build against
// Microsoft's Debugging.Platform.DbgEng NuGet headers/libs; never ships in app.
#include <windows.h>
#include <dbgeng.h>
#include <cstdio>
#include <string>

struct ProbeOutput final : IDebugOutputCallbacks {
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void** value) override {
        if (iid == __uuidof(IUnknown) || iid == __uuidof(IDebugOutputCallbacks)) { *value = this; return S_OK; }
        *value = nullptr; return E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return 1; }
    ULONG STDMETHODCALLTYPE Release() override { return 1; }
    HRESULT STDMETHODCALLTYPE Output(ULONG, PCSTR text) override { std::fputs(text, stdout); std::fflush(stdout); return S_OK; }
};

int main(int argc, char** argv) {
    if (argc < 2) return 2;
    IDebugClient* client = nullptr;
    IDebugControl* control = nullptr;
    HRESULT hr = DebugCreate(__uuidof(IDebugClient), reinterpret_cast<void**>(&client));
    if (FAILED(hr)) return 3;
    client->QueryInterface(__uuidof(IDebugControl), reinterpret_cast<void**>(&control));
    control->AddEngineOptions(DEBUG_ENGOPT_INITIAL_BREAK);
    ProbeOutput output; client->SetOutputCallbacks(&output);
    client->SetOutputMask(DEBUG_OUTPUT_NORMAL | DEBUG_OUTPUT_ERROR | DEBUG_OUTPUT_WARNING | DEBUG_OUTPUT_EXTENSION_WARNING | DEBUG_OUTPUT_DEBUGGEE);
    std::string command = argv[1];
    hr = client->CreateProcess(0, command.data(), DEBUG_ONLY_THIS_PROCESS);
    if (FAILED(hr)) { std::printf("CreateProcess HRESULT=%08lx\n", hr); return 4; }
    control->WaitForEvent(0, 30000);
    control->Execute(DEBUG_OUTCTL_ALL_CLIENTS, ".sympath srv*artifacts/symbols*https://msdl.microsoft.com/download/symbols", DEBUG_EXECUTE_DEFAULT);
    control->Execute(DEBUG_OUTCTL_ALL_CLIENTS, "sxe 0xc0000374", DEBUG_EXECUTE_DEFAULT);
    control->Execute(DEBUG_OUTCTL_ALL_CLIENTS, "sxe av", DEBUG_EXECUTE_DEFAULT);
    if (argc > 3) control->Execute(DEBUG_OUTCTL_ALL_CLIENTS, "bu MRM!MrmAllocateBuffer", DEBUG_EXECUTE_DEFAULT);
    const bool capacityOnly = argc > 3 && std::string(argv[3]) == "capacity";
    for (int i = 0; i < 15; ++i) {
        control->SetExecutionStatus(DEBUG_STATUS_GO);
        hr = control->WaitForEvent(0, 60000);
        if (FAILED(hr)) break;
        if (argc > 3 && i == 0) {
            control->Execute(DEBUG_OUTCTL_ALL_CLIENTS, ".printf \"ALLOCATION size=%p\\n\", @rcx; r @$t0=@rcx; gu", DEBUG_EXECUTE_DEFAULT);
            control->WaitForEvent(0, 30000);
            if (capacityOnly) {
                control->Execute(DEBUG_OUTCTL_ALL_CLIENTS, ".printf \"CAPACITY allocation=%p bytes=%p\\n\", @rax, @$t0; r @$t1=@rax; bc *; bp KERNELBASE!PathCchCombineEx", DEBUG_EXECUTE_DEFAULT);
                continue;
            }
            control->Execute(DEBUG_OUTCTL_ALL_CLIENTS, ".printf \"ALLOCATION address=%p size=%p\\n\", @rax, @$t0; r @$t1=@rax; bc *; ba w 1 (@$t1+@$t0)", DEBUG_EXECUTE_DEFAULT);
            control->Execute(DEBUG_OUTCTL_ALL_CLIENTS, "bp KERNELBASE!PathCchCombineEx \".printf \\\"COMBINE output=%p chars=%p flags=%p\\\\n\\\", @rcx, @rdx, poi(@rsp+0x28); du @r8; du @r9; g\"", DEBUG_EXECUTE_DEFAULT);
            continue;
        }
        if (capacityOnly) {
            control->Execute(DEBUG_OUTCTL_ALL_CLIENTS, ".printf \"CAPACITY output=%p chars=%p allocationBytes=%p\\n\", @rcx, @rdx, @$t0; du @r8; du @r9; kv; lm m MRM", DEBUG_EXECUTE_DEFAULT);
            break; // Deliberately stop the isolated probe before any UI input.
        }
        control->Execute(DEBUG_OUTCTL_ALL_CLIENTS, ".lastevent; .exr -1; r; ub @rip L8; du @$t1; kv; lm; uf MRM!MrmAllocateBuffer; uf MRM!MrmFreeResource", DEBUG_EXECUTE_DEFAULT);
        control->Execute(DEBUG_OUTCTL_ALL_CLIENTS, ".load sos", DEBUG_EXECUTE_DEFAULT);
        control->Execute(DEBUG_OUTCTL_ALL_CLIENTS, "!clrstack", DEBUG_EXECUTE_DEFAULT);
        control->Execute(DEBUG_OUTCTL_ALL_CLIENTS, "dq MRM+0x3a118 L1; ln poi(MRM+0x3a118); dq MRM+0x3a0e0 L1; ln poi(MRM+0x3a0e0); dq MRM+0x3a090 L1; ln poi(MRM+0x3a090); !peb", DEBUG_EXECUTE_DEFAULT);
        ULONG type = 0; ULONG process = 0; ULONG thread = 0;
        control->GetLastEventInformation(&type, &process, &thread, nullptr, 0, nullptr, nullptr, 0, nullptr);
        if (type == DEBUG_EVENT_EXCEPTION) {
            // A full isolated dump is local only (can contain test credentials).
            if (argc > 2) client->WriteDumpFile(argv[2], DEBUG_DUMP_SMALL);
            break;
        }
        if (type == DEBUG_EVENT_EXIT_PROCESS) break;
    }
    client->EndSession(DEBUG_END_ACTIVE_TERMINATE);
    control->Release(); client->Release();
    return 0;
}
