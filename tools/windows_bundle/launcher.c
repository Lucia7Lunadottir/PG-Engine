/*
 * Запускатель Windows-программы на Python: лежит рядом с папкой python\ и запускает в ней
 * pythonw.exe с главным файлом программы (APP_SCRIPT из launcher_config.h).
 * Своя папка dotnet\ рядом — первой в PATH. Вывод Python пишется в logs\start.log;
 * если программа закрылась с ошибкой — окно с путём к журналу.
 */
#include <windows.h>
#include <wchar.h>
#include "launcher_config.h"

#define LONGEST_LINE 32768

static void folder_of_this_program(wchar_t *folder)
{
    GetModuleFileNameW(NULL, folder, MAX_PATH);
    *wcsrchr(folder, L'\\') = 0;
}

static void put_own_dotnet_first(const wchar_t *folder)
{
    wchar_t dotnet[MAX_PATH];
    swprintf(dotnet, MAX_PATH, L"%ls\\dotnet\\dotnet.exe", folder);
    if (GetFileAttributesW(dotnet) == INVALID_FILE_ATTRIBUTES)
        return;
    wchar_t dotnet_folder[MAX_PATH];
    swprintf(dotnet_folder, MAX_PATH, L"%ls\\dotnet", folder);
    static wchar_t old_path[LONGEST_LINE];
    static wchar_t new_path[LONGEST_LINE];
    GetEnvironmentVariableW(L"PATH", old_path, LONGEST_LINE);
    swprintf(new_path, LONGEST_LINE, L"%ls;%ls", dotnet_folder, old_path);
    SetEnvironmentVariableW(L"PATH", new_path);
    SetEnvironmentVariableW(L"DOTNET_ROOT", dotnet_folder);
    SetEnvironmentVariableW(L"DOTNET_CLI_TELEMETRY_OPTOUT", L"1");
}

static HANDLE open_log(const wchar_t *folder, wchar_t *log_path)
{
    wchar_t logs[MAX_PATH];
    swprintf(logs, MAX_PATH, L"%ls\\logs", folder);
    CreateDirectoryW(logs, NULL);
    swprintf(log_path, MAX_PATH, L"%ls\\start.log", logs);
    SECURITY_ATTRIBUTES inherited = { sizeof inherited, NULL, TRUE };
    return CreateFileW(log_path, GENERIC_WRITE, FILE_SHARE_READ, &inherited, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
}

static void show_error(const wchar_t *text)
{
    MessageBoxW(NULL, text, APP_NAME, MB_OK | MB_ICONERROR);
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE previous, PWSTR arguments, int show)
{
    (void)instance;
    (void)previous;
    (void)show;
    wchar_t folder[MAX_PATH];
    folder_of_this_program(folder);
    put_own_dotnet_first(folder);
    SetEnvironmentVariableW(L"PYTHONUTF8", L"1");

    static wchar_t line[LONGEST_LINE];
    swprintf(line, LONGEST_LINE, L"\"%ls\\python\\pythonw.exe\" \"%ls\\%ls\" %ls", folder, folder, APP_SCRIPT, arguments);

    wchar_t log_path[MAX_PATH];
    HANDLE log = open_log(folder, log_path);
    STARTUPINFOW start = { sizeof start };
    if (log != INVALID_HANDLE_VALUE) {
        start.dwFlags = STARTF_USESTDHANDLES;
        start.hStdOutput = log;
        start.hStdError = log;
        start.hStdInput = GetStdHandle(STD_INPUT_HANDLE);
    }
    PROCESS_INFORMATION started;
    if (!CreateProcessW(NULL, line, NULL, NULL, TRUE, 0, NULL, folder, &start, &started)) {
        show_error(L"Не удалось запустить python\\pythonw.exe: папка программы неполная.");
        return 1;
    }
    WaitForSingleObject(started.hProcess, INFINITE);
    DWORD code = 0;
    GetExitCodeProcess(started.hProcess, &code);
    CloseHandle(started.hProcess);
    CloseHandle(started.hThread);
    if (log != INVALID_HANDLE_VALUE)
        CloseHandle(log);
    if (code != 0) {
        static wchar_t text[MAX_PATH * 2];
        swprintf(text, MAX_PATH * 2, L"Программа закрылась с ошибкой (код %lu).\nЖурнал: %ls", (unsigned long)code, log_path);
        show_error(text);
    }
    return (int)code;
}
