#include "SkillEffectFilter.h"

#include <windows.h>

#include <cstdint>
#include <iostream>

namespace {

bool g_effectsOff = false;

bool ShouldRender(std::uint64_t effectId, std::uint64_t kind, std::uint32_t owner, std::uint32_t flags) {
    SefEffectContext ctx{};
    ctx.struct_size = sizeof(ctx);
    ctx.abi_version = SEF_ABI_VERSION;
    ctx.effect_id = effectId;
    ctx.kind_mask = kind;
    ctx.owner_mask = owner;
    ctx.flags = flags;
    return Sef_ShouldRender(&ctx) != 0;
}

void FillRectColor(HDC dc, int left, int top, int right, int bottom, COLORREF color) {
    RECT r{left, top, right, bottom};
    HBRUSH brush = CreateSolidBrush(color);
    FillRect(dc, &r, brush);
    DeleteObject(brush);
}

void DrawFilledEllipse(HDC dc, int left, int top, int right, int bottom, COLORREF fill, COLORREF outline) {
    HBRUSH brush = CreateSolidBrush(fill);
    HPEN pen = CreatePen(PS_SOLID, 3, outline);
    HGDIOBJ oldBrush = SelectObject(dc, brush);
    HGDIOBJ oldPen = SelectObject(dc, pen);
    Ellipse(dc, left, top, right, bottom);
    SelectObject(dc, oldPen);
    SelectObject(dc, oldBrush);
    DeleteObject(pen);
    DeleteObject(brush);
}

void DrawRing(HDC dc, int left, int top, int right, int bottom, COLORREF color) {
    HBRUSH brush = static_cast<HBRUSH>(GetStockObject(HOLLOW_BRUSH));
    HPEN pen = CreatePen(PS_SOLID, 8, color);
    HGDIOBJ oldBrush = SelectObject(dc, brush);
    HGDIOBJ oldPen = SelectObject(dc, pen);
    Ellipse(dc, left, top, right, bottom);
    SelectObject(dc, oldPen);
    SelectObject(dc, oldBrush);
    DeleteObject(pen);
}

void ApplySimpleMode(bool effectsOff) {
    g_effectsOff = effectsOff;
    Sef_ApplyPreset(effectsOff ? SEF_PRESET_HIDE_ALL_SKILL_VFX : SEF_PRESET_PASS_THROUGH);
    std::cout << "F9_EFFECTS=" << (g_effectsOff ? "OFF" : "ON") << std::endl;
}

void UpdateWindowTitle(HWND hwnd) {
    SetWindowTextW(
        hwnd,
        g_effectsOff
            ? L"Skill Effect Filter - F9 Demo - EFFECTS OFF"
            : L"Skill Effect Filter - F9 Demo - EFFECTS ON");
}

void ToggleSimpleMode(HWND hwnd) {
    ApplySimpleMode(!g_effectsOff);
    UpdateWindowTitle(hwnd);
    InvalidateRect(hwnd, nullptr, TRUE);
}

void DrawScene(HWND hwnd, HDC dc) {
    RECT client{};
    GetClientRect(hwnd, &client);

    FillRectColor(dc, 0, 0, client.right, client.bottom, RGB(18, 22, 28));
    FillRectColor(dc, 40, 300, client.right - 40, 345, RGB(45, 52, 62));

    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, RGB(238, 238, 242));

    const char* title = g_effectsOff ? "Skill Effects: OFF" : "Skill Effects: ON";
    TextOutA(dc, 24, 20, title, static_cast<int>(lstrlenA(title)));

    const char* help = "Press F9 to toggle effects ON/OFF. Press ESC to close.";
    TextOutA(dc, 24, 48, help, static_cast<int>(lstrlenA(help)));

    // Base actor/gameplay geometry: intentionally outside the visual filter.
    DrawFilledEllipse(dc, 300, 165, 380, 245, RGB(180, 180, 190), RGB(235, 235, 240));

    int drawn = 0;
    if (ShouldRender(0xA100, SEF_KIND_IMPACT, SEF_OWNER_ALLY, SEF_FLAG_NONE)) {
        DrawFilledEllipse(dc, 130, 120, 250, 240, RGB(40, 110, 235), RGB(115, 180, 255));
        ++drawn;
    }

    if (ShouldRender(0xB200, SEF_KIND_GROUND, SEF_OWNER_ENEMY, SEF_FLAG_CRITICAL_TELEGRAPH)) {
        DrawRing(dc, 430, 105, 595, 270, RGB(245, 190, 40));
        ++drawn;
    }

    if (ShouldRender(0xC300, SEF_KIND_COSMETIC, SEF_OWNER_SELF, SEF_FLAG_NONE)) {
        DrawRing(dc, 270, 135, 410, 275, RGB(185, 70, 235));
        ++drawn;
    }

    char status[64]{};
    wsprintfA(status, "Rendered VFX: %d", drawn);
    TextOutA(dc, 24, 78, status, lstrlenA(status));
}

LRESULT CALLBACK WindowProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam) {
    switch (msg) {
        case WM_CREATE:
            ApplySimpleMode(false);
            UpdateWindowTitle(hwnd);
            return 0;

        case WM_KEYDOWN:
            if (wParam == VK_F9) {
                // Ignore key-repeat so one physical press means one toggle.
                if ((lParam & (1LL << 30)) == 0) {
                    ToggleSimpleMode(hwnd);
                }
                return 0;
            }
            if (wParam == VK_ESCAPE) {
                DestroyWindow(hwnd);
                return 0;
            }
            break;

        case WM_PAINT: {
            PAINTSTRUCT ps{};
            HDC dc = BeginPaint(hwnd, &ps);
            DrawScene(hwnd, dc);
            EndPaint(hwnd, &ps);
            return 0;
        }

        case WM_DESTROY:
            PostQuitMessage(0);
            return 0;
    }

    return DefWindowProcW(hwnd, msg, wParam, lParam);
}

} // namespace

int WINAPI WinMain(HINSTANCE instance, HINSTANCE, LPSTR, int showCmd) {
    const wchar_t* className = L"SkillEffectFilterF9Demo";

    WNDCLASSW wc{};
    wc.lpfnWndProc = WindowProc;
    wc.hInstance = instance;
    wc.lpszClassName = className;
    wc.hCursor = LoadCursor(nullptr, IDC_ARROW);
    wc.hbrBackground = static_cast<HBRUSH>(GetStockObject(BLACK_BRUSH));

    if (!RegisterClassW(&wc) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) {
        return 2;
    }

    HWND hwnd = CreateWindowExW(
        0,
        className,
        L"Skill Effect Filter - F9 ON/OFF Demo",
        WS_OVERLAPPEDWINDOW,
        CW_USEDEFAULT,
        CW_USEDEFAULT,
        760,
        430,
        nullptr,
        nullptr,
        instance,
        nullptr);

    if (!hwnd) {
        return 3;
    }

    ShowWindow(hwnd, showCmd);
    UpdateWindow(hwnd);

    MSG msg{};
    while (GetMessageW(&msg, nullptr, 0, 0) > 0) {
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }

    return static_cast<int>(msg.wParam);
}
