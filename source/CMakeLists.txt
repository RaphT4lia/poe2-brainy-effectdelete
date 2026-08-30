cmake_minimum_required(VERSION 3.24)
project(SkillEffectFilterSdk LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

add_library(SkillEffectFilter SHARED
    src/SkillEffectFilter.cpp
)

target_include_directories(SkillEffectFilter
    PUBLIC
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)

target_compile_definitions(SkillEffectFilter PRIVATE SKILL_EFFECT_FILTER_EXPORTS)

if(MSVC)
    target_compile_options(SkillEffectFilter PRIVATE /W4 /permissive-)
else()
    target_compile_options(SkillEffectFilter PRIVATE -Wall -Wextra -Wpedantic)
endif()

add_executable(SkillEffectFilterTests
    tests/SkillEffectFilterTests.cpp
)
target_link_libraries(SkillEffectFilterTests PRIVATE SkillEffectFilter)

add_executable(SkillEffectFilterExample
    examples/IntegrationExample.cpp
)
target_link_libraries(SkillEffectFilterExample PRIVATE SkillEffectFilter)

add_executable(SkillEffectVisualIntegration
    examples/VisualIntegrationHarness.cpp
)
target_link_libraries(SkillEffectVisualIntegration PRIVATE SkillEffectFilter gdi32)

add_executable(SkillEffectF9Demo WIN32
    examples/F9TogglePreview.cpp
)
target_link_libraries(SkillEffectF9Demo PRIVATE SkillEffectFilter gdi32)

add_executable(V5CatalogBuilder
    tools/V5CatalogBuilder.cpp
)

if(MSVC)
    target_compile_options(V5CatalogBuilder PRIVATE /W4 /permissive-)
else()
    target_compile_options(V5CatalogBuilder PRIVATE -Wall -Wextra -Wpedantic)
endif()

enable_testing()
add_test(NAME SkillEffectFilterTests COMMAND SkillEffectFilterTests)
add_test(
    NAME SkillEffectVisualIntegration
    COMMAND SkillEffectVisualIntegration "${CMAKE_CURRENT_BINARY_DIR}/visual_evidence"
)
add_test(NAME V5CatalogBuilderSelfTest COMMAND V5CatalogBuilder --self-test)

install(TARGETS SkillEffectFilter
    RUNTIME DESTINATION runtime
    LIBRARY DESTINATION runtime
    ARCHIVE DESTINATION lib
)
install(FILES include/SkillEffectFilter.h DESTINATION include)
