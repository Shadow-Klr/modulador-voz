/*
    Loopback.cpp

    Instancia unica del bufer circular, en memoria no paginable y protegida con
    un spin lock porque los dos flujos se atienden desde temporizadores (DPC).
*/

#include "definitions.h"
#include "AudioRing.h"
#include "Loopback.h"

#pragma code_seg()

static AudioRing    g_Ring;
static KSPIN_LOCK   g_RingLock;

void LoopbackInit()
{
    KeInitializeSpinLock(&g_RingLock);
    g_Ring.Reset();
}

void LoopbackReset()
{
    KIRQL oldIrql;
    KeAcquireSpinLock(&g_RingLock, &oldIrql);
    g_Ring.Reset();
    KeReleaseSpinLock(&g_RingLock, oldIrql);
}

void LoopbackWrite(_In_reads_bytes_opt_(Bytes) const BYTE* Source, _In_ ULONG Bytes)
{
    KIRQL oldIrql;
    KeAcquireSpinLock(&g_RingLock, &oldIrql);
    g_Ring.Write(Source, Bytes);
    KeReleaseSpinLock(&g_RingLock, oldIrql);
}

void LoopbackRead(_Out_writes_bytes_(Bytes) BYTE* Destination, _In_ ULONG Bytes)
{
    KIRQL oldIrql;
    KeAcquireSpinLock(&g_RingLock, &oldIrql);
    g_Ring.Read(Destination, Bytes);
    KeReleaseSpinLock(&g_RingLock, oldIrql);
}
