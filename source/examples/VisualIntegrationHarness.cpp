#include "SkillEffectFilter.h"

#include <windows.h>

#include <cstdint>
#include <filesystem>
#include <fstream>
#include <iomanip>
#include <iostream>
#include <string>

namespace {
constexpr int kWidth = 640;
constexpr int kHeight = 360;

struct Surface {
    HDC dc = nullptr;
    HBITMAP bitmap = nullptr;
    HGDIOBJ oldBitmap = nullptr;
    std::uint32_t* pixels = nullptr;
};

struct RenderResult {
    std::uint64_t hash = 0;
    int drawnEffects = 0;
    SefStats stats{};
};

Surface CreateSurface() {
    Surface s{};
    s.dc = CreateCompatibleDC(nullptr);

    BITMAPINFO bmi{};
    bmi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    bmi.bmiHeader.biWidth = kWidth;
    bmi.bmiHeader.biHeight = -kHeight;
    bmi.bmiHeader.biPlanes = 1;
    bmi.bmiHeader.biBitCount = 32;
    bmi.bmiHeader.biCompression = BI_RGB;

    void* bits = nullptr;
    s.bitmap = CreateDIBSection(s.dc, &bmi, DIB_RGB_COLORS, &bits, nullptr, 0);
    s.pixels = static_cast<std::uint32_t*>(bits);
    s.oldBitmap = SelectObject(s.dc, s.bitmap);
    return s;
}

void DestroySurface(Surface& s) {
    if (s.dc && s.oldBitmap) {
        SelectObject(s.dc, s.oldBitmap);
    }
    if (s.bitmap) {
        DeleteObject(s.bitmap);
    }
    if (s.dc) {
        DeleteDC(s.dc);
    }
    s = {};
}

std::uint64_t HashPixels(const std::uint32_t* pixels) {
    constexpr std::uint64_t kOffset = 1469598103934665603ull;
    constexpr std::uint64_t kPrime = 1099511628211ull;
    std::uint64_t hash = kOffset;
    const auto* bytes = reinterpret_cast<const std::uint8_t*>(pixels);
    const std::size_t byteCount = static_cast<std::size_t>(kWidth) * kHeight * sizeof(std::uint32_t);
    for (std::size_t i = 0; i < byteCount; ++i) {
        hash ^= bytes[i];
        hash *= kPrime;
    }
    return hash;
}

bool SaveBmp(const std::filesystem::path& path, const std::uint32_t* pixels) {
    BITMAPFILEHEADER fileHeader{};
    BITMAPINFOHEADER infoHeader{};

    infoHeader.biSize = sizeof(BITMAPINFOHEADER);
    infoHeader.biWidth = kWidth;
    infoHeader.biHeight = -kHeight;
    infoHeader.biPlanes = 1;
    infoHeader.biBitCount = 32;
    infoHeader.biCompression = BI_RGB;
    infoHeader.biSizeImage = kWidth * kHeight * 4;

    fileHeader.bfType = 0x4D42;
    fileHeader.bfOffBits = sizeof(BITMAPFILEHEADER) + sizeof(BITMAPINFOHEADER);
    fileHeader.bfSize = fileHeader.bfOffBits + infoHeader.biSizeImage;

    std::ofstream out(path, std::ios::binary);
    if (!out) {
        return false;
    }
    out.write(reinterpret_cast<const char*>(&fileHeader), sizeof(fileHeader));
    out.write(reinterpret_cast<const char*>(&infoHeader), sizeof(infoHeader));
    out.write(reinterpret_cast<const char*>(pixels), infoHeader.biSizeImage);
    return out.good();
}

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

RenderResult RenderPreset(Surface& surface, int preset) {
    Sef_Reset();
    if (preset != SEF_PRESET_PASS_THROUGH) {
        Sef_ApplyPreset(preset);
    }
    Sef_ResetStats();

    FillRectColor(surface.dc, 0, 0, kWidth, kHeight, RGB(18, 22, 28));
    FillRectColor(surface.dc, 40, 290, 600, 330, RGB(45, 52, 62));

    // Base actor/gameplay geometry is intentionally outside the effect filter.
    DrawFilledEllipse(surface.dc, 280, 150, 360, 230, RGB(180, 180, 190), RGB(235, 235, 240));

    int drawn = 0;

    // Non-critical ally impact VFX.
    if (ShouldRender(0xA100, SEF_KIND_IMPACT, SEF_OWNER_ALLY, SEF_FLAG_NONE)) {
        DrawFilledEllipse(surface.dc, 120, 110, 240, 230, RGB(40, 110, 235), RGB(115, 180, 255));
        ++drawn;
    }

    // Enemy critical telegraph: kept by the reduced preset, hidden by hide-all.
    if (ShouldRender(0xB200, SEF_KIND_GROUND, SEF_OWNER_ENEMY, SEF_FLAG_CRITICAL_TELEGRAPH)) {
        DrawRing(surface.dc, 390, 95, 555, 260, RGB(245, 190, 40));
        ++drawn;
    }

    // Cosmetic self aura.
    if (ShouldRender(0xC300, SEF_KIND_COSMETIC, SEF_OWNER_SELF, SEF_FLAG_NONE)) {
        DrawRing(surface.dc, 250, 120, 390, 260, RGB(185, 70, 235));
        ++drawn;
    }

    RenderResult result{};
    result.hash = HashPixels(surface.pixels);
    result.drawnEffects = drawn;
    result.stats.struct_size = sizeof(result.stats);
    Sef_GetStats(&result.stats);
    return result;
}

RenderResult RenderLocalCombatV5(Surface& surface) {
    Sef_Reset();
    Sef_ApplyPreset(SEF_PRESET_HIDE_LOCAL_COMBAT_VFX);
    Sef_ResetStats();

    FillRectColor(surface.dc, 0, 0, kWidth, kHeight, RGB(18, 22, 28));
    FillRectColor(surface.dc, 40, 290, 600, 330, RGB(45, 52, 62));
    DrawFilledEllipse(surface.dc, 280, 150, 360, 230, RGB(180, 180, 190), RGB(235, 235, 240));

    int drawn = 0;

    // These four LocalPlayer combat families must be suppressed by V5.
    if (ShouldRender(0xD001, SEF_KIND_PROJECTILE, SEF_OWNER_SELF, SEF_FLAG_LOCAL_PLAYER)) {
        FillRectColor(surface.dc, 360, 184, 535, 196, RGB(55, 180, 255));
        ++drawn;
    }
    if (ShouldRender(0xD002, SEF_KIND_IMPACT | SEF_KIND_AOE, SEF_OWNER_SELF, SEF_FLAG_LOCAL_PLAYER)) {
        DrawFilledEllipse(surface.dc, 390, 105, 545, 260, RGB(220, 90, 40), RGB(255, 170, 70));
        ++drawn;
    }
    if (ShouldRender(0xD003, SEF_KIND_MELEE, SEF_OWNER_SELF, SEF_FLAG_LOCAL_PLAYER)) {
        DrawRing(surface.dc, 245, 115, 395, 265, RGB(235, 235, 255));
        ++drawn;
    }
    if (ShouldRender(0xD004, SEF_KIND_TRIGGERED, SEF_OWNER_SELF, SEF_FLAG_LOCAL_PLAYER)) {
        DrawFilledEllipse(surface.dc, 250, 85, 390, 135, RGB(130, 80, 240), RGB(210, 170, 255));
        ++drawn;
    }

    // These must remain visible: enemy hazard/projectile, self aura/buff, and unknown owner.
    if (ShouldRender(0xE001, SEF_KIND_GROUND | SEF_KIND_AOE, SEF_OWNER_ENEMY, SEF_FLAG_CRITICAL_TELEGRAPH)) {
        DrawRing(surface.dc, 70, 80, 245, 255, RGB(245, 70, 45));
        ++drawn;
    }
    if (ShouldRender(0xE002, SEF_KIND_PROJECTILE, SEF_OWNER_ENEMY, SEF_FLAG_NONE)) {
        FillRectColor(surface.dc, 85, 270, 250, 282, RGB(255, 190, 40));
        ++drawn;
    }
    if (ShouldRender(0xE003, SEF_KIND_AURA, SEF_OWNER_SELF, SEF_FLAG_LOCAL_PLAYER)) {
        DrawRing(surface.dc, 260, 130, 380, 250, RGB(70, 215, 130));
        ++drawn;
    }
    if (ShouldRender(0xE004, SEF_KIND_BUFF, SEF_OWNER_SELF, SEF_FLAG_LOCAL_PLAYER)) {
        FillRectColor(surface.dc, 295, 92, 345, 110, RGB(80, 220, 160));
        ++drawn;
    }
    if (ShouldRender(0xE005, SEF_KIND_AOE, SEF_OWNER_UNKNOWN, SEF_FLAG_NONE)) {
        DrawRing(surface.dc, 430, 250, 570, 340, RGB(150, 150, 165));
        ++drawn;
    }

    RenderResult result{};
    result.hash = HashPixels(surface.pixels);
    result.drawnEffects = drawn;
    result.stats.struct_size = sizeof(result.stats);
    Sef_GetStats(&result.stats);
    return result;
}

void PrintResult(const char* name, const RenderResult& r) {
    std::cout << name
              << " drawn=" << r.drawnEffects
              << " evaluated=" << r.stats.evaluated
              << " allowed=" << r.stats.allowed
              << " suppressed=" << r.stats.suppressed
              << " preserved=" << r.stats.preserved_by_flag
              << " pixel_hash=0x" << std::hex << std::setw(16) << std::setfill('0') << r.hash
              << std::dec << '\n';
}

int RunSelfTest(const std::filesystem::path& outputDir) {
    std::filesystem::create_directories(outputDir);
    Surface surface = CreateSurface();
    if (!surface.dc || !surface.bitmap || !surface.pixels) {
        std::cerr << "failed to create offscreen renderer\n";
        DestroySurface(surface);
        return 2;
    }

    const RenderResult on = RenderPreset(surface, SEF_PRESET_PASS_THROUGH);
    const bool saveOn = SaveBmp(outputDir / "01_effects_on.bmp", surface.pixels);

    const RenderResult reduced = RenderPreset(surface, SEF_PRESET_HIDE_NONCRITICAL_SKILL_VFX);
    const bool saveReduced = SaveBmp(outputDir / "02_effects_reduced.bmp", surface.pixels);

    const RenderResult off = RenderPreset(surface, SEF_PRESET_HIDE_ALL_SKILL_VFX);
    const bool saveOff = SaveBmp(outputDir / "03_effects_off.bmp", surface.pixels);

    const RenderResult onAgain = RenderPreset(surface, SEF_PRESET_PASS_THROUGH);
    const bool saveOnAgain = SaveBmp(outputDir / "04_effects_on_again.bmp", surface.pixels);

    const RenderResult v5 = RenderLocalCombatV5(surface);
    const bool saveV5 = SaveBmp(outputDir / "05_v5_local_combat.bmp", surface.pixels);

    DestroySurface(surface);

    PrintResult("ON", on);
    PrintResult("REDUCED", reduced);
    PrintResult("OFF", off);
    PrintResult("ON_AGAIN", onAgain);
    PrintResult("V5_LOCAL_COMBAT", v5);

    bool ok = true;
    ok = ok && saveOn && saveReduced && saveOff && saveOnAgain && saveV5;
    ok = ok && on.drawnEffects == 3;
    ok = ok && reduced.drawnEffects == 1;
    ok = ok && off.drawnEffects == 0;
    ok = ok && onAgain.drawnEffects == 3;
    ok = ok && v5.drawnEffects == 5;
    ok = ok && on.hash != reduced.hash;
    ok = ok && reduced.hash != off.hash;
    ok = ok && on.hash != off.hash;
    ok = ok && onAgain.hash == on.hash;
    ok = ok && reduced.stats.suppressed == 2;
    ok = ok && reduced.stats.preserved_by_flag == 1;
    ok = ok && off.stats.suppressed == 3;
    ok = ok && v5.stats.evaluated == 9;
    ok = ok && v5.stats.suppressed == 4;
    ok = ok && v5.stats.allowed == 5;

    std::cout << "VISUAL_INTEGRATION=" << (ok ? "PASS" : "FAIL") << '\n';
    std::cout << "evidence_dir=" << outputDir.string() << '\n';
    return ok ? 0 : 1;
}
} // namespace

int main(int argc, char** argv) {
    std::filesystem::path outputDir = "visual_evidence";
    if (argc >= 2) {
        outputDir = argv[1];
    }
    return RunSelfTest(outputDir);
}
