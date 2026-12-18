/*
    Loopback.h

    Union interna: lo que se reproduce en el altavoz virtual se graba en el
    microfono virtual. Se puede llamar hasta DISPATCH_LEVEL.
*/

#pragma once

void LoopbackInit();
void LoopbackReset();

// Source == NULL escribe silencio.
void LoopbackWrite(_In_reads_bytes_opt_(Bytes) const BYTE* Source, _In_ ULONG Bytes);
void LoopbackRead(_Out_writes_bytes_(Bytes) BYTE* Destination, _In_ ULONG Bytes);
