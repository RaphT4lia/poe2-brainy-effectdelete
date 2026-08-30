#include <algorithm>
#include <cctype>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <map>
#include <string>
#include <string_view>
#include <vector>

namespace fs = std::filesystem;

namespace {

struct Classification {
    std::string family;
    std::string confidence;
    std::string scopeHint;
};

std::string Lower(std::string value) {
    std::transform(value.begin(), value.end(), value.begin(), [](unsigned char c) {
        return static_cast<char>(std::tolower(c));
    });
    std::replace(value.begin(), value.end(), '\\', '/');
    return value;
}

bool Has(std::string_view text, std::string_view token) {
    return text.find(token) != std::string_view::npos;
}

bool HasAny(std::string_view text, std::initializer_list<std::string_view> tokens) {
    for (const auto token : tokens) {
        if (Has(text, token)) return true;
    }
    return false;
}

std::string ScopeHint(std::string_view path) {
    if (HasAny(path, {"/monsters_effects/", "/monster_effects/", "/boss/", "/bosses/"})) {
        return "enemy_or_monster";
    }
    if (HasAny(path, {"/environment/", "/hideout/", "/terrain/", "/weather/"})) {
        return "environment";
    }
    if (Has(path, "/microtransactions/")) {
        return "cosmetic_or_mtx";
    }
    if (HasAny(path, {"/supports/", "/aura/", "/buff/", "/player_resources/", "/summon/", "/minion/", "/totem/"})) {
        return "noncombat_or_unselected";
    }
    if (HasAny(path, {"metadata/effects/spells/", "metadata/projectiles/"})) {
        return "player_candidate";
    }
    return "other";
}

Classification Classify(std::string path) {
    path = Lower(std::move(path));
    const auto scope = ScopeHint(path);

    if (Has(path, "metadata/projectiles/")) {
        return {"Projectile", "high", scope};
    }
    if (HasAny(path, {"/projectile", "projectile.", "_projectile", "_proj", "/proj_", "missile", "arrow", "bolt"})) {
        return {"Projectile", "medium", scope};
    }

    if (HasAny(path, {"trigger", "onhit", "on_hit", "oncrit", "on_crit", "onkill", "on_kill", "caston", "cast_on", "retaliat"})) {
        return {"TriggeredEffect", "high", scope};
    }
    if (Has(path, "proc")) {
        return {"TriggeredEffect", "medium", scope};
    }

    if (HasAny(path, {"aoe", "areaeffect", "area_effect", "explosion", "explode", "impact", "blast", "nova", "shockwave", "detonat"})) {
        return {"AOE/Explosion", "high", scope};
    }
    if (HasAny(path, {"bomb", "burst", "pulse"})) {
        return {"AOE/Explosion", "medium", scope};
    }

    if (HasAny(path, {"melee", "slash", "strike", "swing", "cleave", "stab", "sweep", "slam", "whirl", "lunge", "smash"})) {
        return {"Melee", "high", scope};
    }
    if (HasAny(path, {"weaponwind", "scythe", "spearfield"})) {
        return {"Melee", "medium", scope};
    }

    return {"Other", "none", scope};
}

bool LooksRelevant(std::string_view path) {
    return HasAny(path, {
        "metadata/effects/spells/",
        "metadata/projectiles/",
        "metadata/effects/skills/",
        "metadata/effects/characters/",
        "metadata/effects/weapons/"
    });
}

int SelfTest() {
    struct Case { const char* path; const char* expected; };
    const std::vector<Case> cases = {
        {"metadata/projectiles/foo.ot.bundle.bin", "Projectile"},
        {"metadata/effects/spells/crossbow/foo_projectile.ao.bundle.bin", "Projectile"},
        {"metadata/effects/spells/foo/on_hit_burst.ao.bundle.bin", "TriggeredEffect"},
        {"metadata/effects/spells/foo/explosion.ao.bundle.bin", "AOE/Explosion"},
        {"metadata/effects/spells/foo/frostbomb.ao.bundle.bin", "AOE/Explosion"},
        {"metadata/effects/spells/foo/whirling_slash.ao.bundle.bin", "Melee"},
        {"metadata/effects/spells/supports/guard.epk.bundle.bin", "Other"},
    };

    int failures = 0;
    for (const auto& c : cases) {
        const auto got = Classify(c.path).family;
        if (got != c.expected) {
            std::cerr << "SELFTEST FAIL path=" << c.path << " expected=" << c.expected << " got=" << got << '\n';
            ++failures;
        }
    }
    if (ScopeHint("metadata/effects/spells/monsters_effects/foo/explosion.ao.bundle.bin") != "enemy_or_monster") {
        std::cerr << "SELFTEST FAIL monster scope\n";
        ++failures;
    }
    if (ScopeHint("metadata/effects/environment/foo.ao.bundle.bin") != "environment") {
        std::cerr << "SELFTEST FAIL environment scope\n";
        ++failures;
    }

    if (failures == 0) {
        std::cout << "V5CatalogBuilder SELFTEST PASS\n";
        return 0;
    }
    return 1;
}

} // namespace

int main(int argc, char** argv) {
    if (argc == 2 && std::string_view(argv[1]) == "--self-test") {
        return SelfTest();
    }
    if (argc != 3) {
        std::cerr << "Usage: V5CatalogBuilder <Bundles2/Content root> <output.tsv>\n";
        return 2;
    }

    const fs::path root = fs::path(argv[1]);
    const fs::path output = fs::path(argv[2]);
    if (!fs::exists(root) || !fs::is_directory(root)) {
        std::cerr << "Input root is not a directory: " << root.string() << '\n';
        return 3;
    }

    std::error_code ec;
    fs::create_directories(output.parent_path(), ec);
    if (ec) {
        std::cerr << "Failed to create output directory: " << ec.message() << '\n';
        return 4;
    }

    std::ofstream out(output, std::ios::binary);
    if (!out) {
        std::cerr << "Failed to open output: " << output.string() << '\n';
        return 5;
    }

    out << "family\tconfidence\tscope_hint\towner_verification_required\tresource_path\n";

    std::map<std::string, std::uint64_t> familyCounts;
    std::map<std::string, std::uint64_t> scopeCounts;
    std::uint64_t totalFiles = 0;
    std::uint64_t relevantFiles = 0;

    for (fs::recursive_directory_iterator it(root, fs::directory_options::skip_permission_denied, ec), end; it != end; it.increment(ec)) {
        if (ec) {
            ec.clear();
            continue;
        }
        if (!it->is_regular_file(ec)) continue;
        ++totalFiles;

        auto rel = fs::relative(it->path(), root, ec).generic_string();
        if (ec) {
            ec.clear();
            continue;
        }
        auto lowered = Lower(rel);
        if (!LooksRelevant(lowered)) continue;

        ++relevantFiles;
        const auto c = Classify(lowered);
        ++familyCounts[c.family];
        ++scopeCounts[c.scopeHint];
        out << c.family << '\t'
            << c.confidence << '\t'
            << c.scopeHint << '\t'
            << "true\t"
            << lowered << '\n';
    }

    out.flush();
    if (!out.good()) {
        std::cerr << "Failed while writing catalog\n";
        return 6;
    }

    std::cout << "V5_CATALOG_BUILD=PASS\n";
    std::cout << "total_files=" << totalFiles << " relevant_files=" << relevantFiles << '\n';
    for (const auto& [family, count] : familyCounts) {
        std::cout << "family[" << family << "]=" << count << '\n';
    }
    for (const auto& [scope, count] : scopeCounts) {
        std::cout << "scope[" << scope << "]=" << count << '\n';
    }
    std::cout << "owner_verification_required=true\n";
    std::cout << "output=" << output.string() << '\n';
    return 0;
}
