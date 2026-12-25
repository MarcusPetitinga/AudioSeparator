(() => {
    /** @typedef {{ fileName: string, name: string, kind: string, url: string }} AudioLibraryEntry */

    const list = document.getElementById('savedSearchAudioList');
    if (!(list instanceof HTMLElement)) return;

    const libraryUrl = list.dataset.libraryUrl;
    const chordUrl = list.dataset.chordUrl;
    if (!libraryUrl || !chordUrl) {
        list.textContent = 'A lista de áudios pesquisados não está disponível.';
        return;
    }

    async function loadSavedSearches() {
        try {
            const response = await fetch(libraryUrl, { headers: { Accept: 'application/json' } });
            if (!response.ok) throw new Error(`Falha ao carregar os áudios (${response.status}).`);
            const payload = await response.json();
            if (!Array.isArray(payload)) throw new Error('A resposta da biblioteca não tem o formato esperado.');
            /** @type {AudioLibraryEntry[]} */
            const entries = payload;
            list.replaceChildren();
            let hasSearches = false;
            for (const entry of entries) {
                if (entry.kind !== 'Pesquisa') continue;
                hasSearches = true;
                const item = document.createElement('div');
                item.className = 'border border-secondary rounded p-2';
                item.setAttribute('role', 'listitem');
                const title = document.createElement('strong');
                title.textContent = entry.name;
                const audio = document.createElement('audio');
                audio.controls = true;
                audio.preload = 'none';
                audio.className = 'w-100 my-2';
                audio.src = entry.url;
                const select = document.createElement('a');
                select.className = 'btn btn-outline-info';
                select.textContent = 'Selecionar e gerar cifra local';
                select.href = `${chordUrl}?source=${encodeURIComponent(entry.fileName)}`;
                item.append(title, audio, select);
                list.append(item);
            }
            if (!hasSearches) list.textContent = 'Nenhum áudio pesquisado foi salvo ainda.';
        } catch (error) {
            list.textContent = `Não foi possível carregar os áudios pesquisados: ${error instanceof Error ? error.message : String(error)}`;
        }
    }

    loadSavedSearches();
})();
