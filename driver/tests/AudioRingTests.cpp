// Pruebas en modo usuario del bufer circular del driver.
// Compilar: cl /nologo /W4 /WX /EHsc driver\tests\AudioRingTests.cpp

#include "../src/Main/AudioRing.h"

#include <cstdio>
#include <vector>

static AudioRing g_ring;
static int g_failures = 0;

#define CHECK(cond) \
    do { if (!(cond)) { std::printf("FALLO %s:%d  %s\n", __func__, __LINE__, #cond); ++g_failures; } } while (0)

static const unsigned int kFrame = 4;
static const unsigned int k10ms = 10 * RING_BYTES_PER_MS;

// Genera tramas numeradas (a partir de 1) para detectar saltos y repeticiones.
struct Source
{
    unsigned int next = 1;
    void Write(unsigned int bytes)
    {
        std::vector<unsigned int> frames(bytes / kFrame);
        for (auto& f : frames) f = next++;
        g_ring.Write(reinterpret_cast<const unsigned char*>(frames.data()), bytes);
    }
};

static std::vector<unsigned int> Read(unsigned int bytes)
{
    std::vector<unsigned int> frames(bytes / kFrame, 0xCCCCCCCCu);
    g_ring.Read(reinterpret_cast<unsigned char*>(frames.data()), bytes);
    return frames;
}

static bool IsSilence(const std::vector<unsigned int>& v)
{
    for (auto f : v) if (f != 0) return false;
    return true;
}

static void EmptyGivesSilence()
{
    g_ring.Reset();
    CHECK(IsSilence(Read(k10ms)));
}

static void ContinuousStreamHasNoGaps()
{
    g_ring.Reset();
    Source src;
    unsigned int expected = 0;
    for (int i = 0; i < 5000; ++i) // da muchas vueltas al bufer
    {
        src.Write(k10ms);
        for (auto f : Read(k10ms))
        {
            if (expected == 0) { if (f != 0) expected = f + 1; continue; }
            if (f != expected) { CHECK(f == expected); return; }
            ++expected;
        }
    }
    CHECK(expected > 1);
}

// El altavoz y el microfono no se atienden a la vez: un bloque puede retrasarse.
static void LateBlockHasNoGaps()
{
    g_ring.Reset();
    Source src;
    unsigned int expected = 0;
    bool ok = true;
    for (int i = 0; i < 1000; ++i)
    {
        const bool late = i > 10 && i % 7 == 0;
        if (!late) src.Write(k10ms);
        for (auto f : Read(k10ms))
        {
            if (expected == 0) { if (f != 0) expected = f + 1; continue; }
            ok = ok && f == expected;
            ++expected;
        }
        if (late) src.Write(k10ms);
    }
    CHECK(ok);
    CHECK(expected > 1);
}

static void LatencyIsBoundedWithoutReader()
{
    g_ring.Reset();
    Source src;
    for (int i = 0; i < 1000; ++i) src.Write(k10ms);
    CHECK(g_ring.fill <= g_ring.HighLevel());
    CHECK(g_ring.fill <= 60 * RING_BYTES_PER_MS);

    auto out = Read(k10ms);
    CHECK(out[0] != 0);
    CHECK(src.next - out[0] <= 60 * RING_BYTES_PER_MS / kFrame); // solo audio reciente
}

static void StopDrainsThenSilenceThenResumes()
{
    g_ring.Reset();
    Source src;
    for (int i = 0; i < 4; ++i) src.Write(k10ms);
    for (int i = 0; i < 10; ++i) Read(k10ms);
    CHECK(IsSilence(Read(k10ms)));

    bool heard = false;
    for (int i = 0; i < 10; ++i) { src.Write(k10ms); heard = heard || !IsSilence(Read(k10ms)); }
    CHECK(heard);
}

static void OversizedBlocksStayInBounds()
{
    g_ring.Reset();
    Source src;
    src.Write(RING_CAPACITY * 3);
    CHECK(g_ring.fill <= RING_CAPACITY);
    CHECK(Read(RING_CAPACITY * 3).size() == RING_CAPACITY * 3 / kFrame);
    CHECK(g_ring.fill == 0);
    CHECK(g_ring.readPos < RING_CAPACITY);
}

static void NullSourceWritesSilence()
{
    g_ring.Reset();
    Source src;
    src.Write(k10ms);
    g_ring.Reset();
    for (int i = 0; i < 5; ++i) g_ring.Write(nullptr, k10ms);
    CHECK(IsSilence(Read(k10ms)));
    CHECK(g_ring.primed);
}

int main()
{
    EmptyGivesSilence();
    ContinuousStreamHasNoGaps();
    LateBlockHasNoGaps();
    LatencyIsBoundedWithoutReader();
    StopDrainsThenSilenceThenResumes();
    OversizedBlocksStayInBounds();
    NullSourceWritesSilence();
    std::printf(g_failures ? "%d comprobaciones fallidas\n" : "Todas las pruebas correctas\n", g_failures);
    return g_failures ? 1 : 0;
}
