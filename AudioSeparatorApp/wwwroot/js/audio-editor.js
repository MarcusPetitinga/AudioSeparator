(() => {
    const segments = document.getElementById('segments');
    const template = document.getElementById('segmentTemplate');
    const timeInputs = '.start-time, .end-time';

    function formatTime(value) {
        const seconds = Math.max(0, Math.floor(value));
        return `${String(Math.floor(seconds / 3600)).padStart(2, '0')}:${String(Math.floor(seconds % 3600 / 60)).padStart(2, '0')}:${String(seconds % 60).padStart(2, '0')}`;
    }

    function parseTime(value) {
        const parts = value.split(':').map(Number);
        return parts.length === 3 && parts.every(Number.isFinite) ? parts[0] * 3600 + parts[1] * 60 + parts[2] : 0;
    }

    function drawTimeline(card) {
        const canvas = card.querySelector('.waveform-timeline');
        const bounds = canvas.getBoundingClientRect();
        if (!bounds.width) return;
        const ratio = window.devicePixelRatio || 1;
        canvas.width = Math.round(bounds.width * ratio);
        canvas.height = Math.round(92 * ratio);
        const context = canvas.getContext('2d');
        context.scale(ratio, ratio);
        const width = bounds.width;
        const height = 92;
        const duration = Number(card.dataset.duration) || 0;
        const start = duration ? Math.min(1, parseTime(card.querySelector('.start-time').value) / duration) * width : 0;
        const end = duration ? Math.min(1, parseTime(card.querySelector('.end-time').value) / duration) * width : width;
        context.fillStyle = '#202a32';
        context.fillRect(0, 0, width, height);
        context.fillStyle = '#00c4cc';
        context.fillRect(start, 0, Math.max(0, end - start), height);
        context.fillStyle = '#162027';
        context.fillRect(0, 0, start, height);
        context.fillRect(end, 0, width - end, height);
        context.strokeStyle = '#d9ffff';
        context.lineWidth = 1;
        context.beginPath();
        context.moveTo(start, 0); context.lineTo(start, height);
        context.moveTo(end, 0); context.lineTo(end, height);
        context.stroke();
        const peaks = card.__waveformPeaks;
        if (peaks) {
            const step = width / peaks.length;
            peaks.forEach((peak, index) => {
                const x = index * step;
                context.fillStyle = x >= start && x <= end ? '#003b42' : '#71818c';
                const barHeight = Math.max(2, peak * (height - 12));
                context.fillRect(x, (height - barHeight) / 2, Math.max(1, step - 1), barHeight);
            });
        }
    }

    function renumberSegments() {
        [...segments.querySelectorAll('.segment-card')].forEach((card, index, cards) => {
            card.querySelector('h3').textContent = `Trecho ${index + 1}`;
            card.querySelector('input[type="file"]').name = `Segments[${index}].File`;
            card.querySelector('.existing-file').name = `Segments[${index}].ExistingFileName`;
            card.querySelector('.start-time').name = `Segments[${index}].StartTime`;
            card.querySelector('.end-time').name = `Segments[${index}].EndTime`;
            card.querySelector('.remove-segment').disabled = cards.length === 1;
            card.querySelector('.move-up').disabled = index === 0;
            card.querySelector('.move-down').disabled = index === cards.length - 1;
            updatePreviewButtons(card, card.dataset.selectionPlaying === 'true');
            drawTimeline(card);
        });
    }

    function updatePreviewButtons(card, isPlaying) {
        card.querySelector('.play-selection').disabled = !card.querySelector('.segment-preview').src;
        card.querySelector('.stop-selection').disabled = !isPlaying;
    }

    async function playSelection(card) {
        const preview = card.querySelector('.segment-preview');
        const start = parseTime(card.querySelector('.start-time').value);
        const end = parseTime(card.querySelector('.end-time').value);
        const duration = Number(card.dataset.duration) || preview.duration;
        if (!preview.src || !Number.isFinite(duration) || end <= start || end > duration) {
            card.querySelector('.waveform-help').textContent = 'Escolha um trecho válido dentro da duração do áudio para ouvir a prévia.';
            return;
        }
        preview.pause();
        preview.currentTime = start;
        try {
            await preview.play();
            card.dataset.selectionPlaying = 'true';
            updatePreviewButtons(card, true);
        } catch (error) {
            card.querySelector('.waveform-help').textContent = `Não foi possível reproduzir o trecho: ${error.message}`;
        }
    }

    function setSelection(card, first, second) {
        const duration = Number(card.dataset.duration) || 0;
        if (!duration) return;
        const preview = card.querySelector('.segment-preview');
        if (card.dataset.selectionPlaying === 'true') preview.pause();
        let start = Math.max(0, Math.min(duration, Math.floor(Math.min(first, second))));
        let end = Math.max(0, Math.min(duration, Math.floor(Math.max(first, second))));
        if (end <= start) {
            start = Math.max(0, Math.min(duration - 1, start));
            end = Math.min(duration, start + 1);
        }
        card.querySelector('.start-time').value = formatTime(start);
        card.querySelector('.end-time').value = formatTime(end);
        drawTimeline(card);
    }

    document.getElementById('addSegment').addEventListener('click', () => {
        segments.appendChild(template.content.firstElementChild.cloneNode(true));
        renumberSegments();
    });

    async function loadWaveform(card, file) {
        card.__waveformPeaks = null;
        drawTimeline(card);
        const help = card.querySelector('.waveform-help');
        if (file.size > 12 * 1024 * 1024) {
            help.textContent = 'Áudio longo: arraste na régua para selecionar o corte; a forma de onda detalhada não é gerada para evitar alto uso de memória.';
            return;
        }
        if (!window.AudioContext) {
            help.textContent = 'Arraste na régua para selecionar o corte; este navegador não oferece decodificação de forma de onda.';
            return;
        }
        let audioContext;
        try {
            audioContext = new AudioContext();
            const buffer = await audioContext.decodeAudioData(await file.arrayBuffer());
            const channel = buffer.getChannelData(0);
            const count = 900;
            const stride = Math.max(1, Math.floor(channel.length / count));
            card.__waveformPeaks = Array.from({ length: count }, (_, index) => {
                let peak = 0;
                for (let sample = index * stride; sample < Math.min(channel.length, (index + 1) * stride); sample++) peak = Math.max(peak, Math.abs(channel[sample]));
                return peak;
            });
            drawTimeline(card);
        } catch {
            card.__waveformPeaks = null;
            help.textContent = 'A forma de onda detalhada não pôde ser decodificada; arraste na régua para selecionar o corte.';
        } finally {
            if (audioContext) await audioContext.close();
        }
    }

    function wirePreviewControls(card) {
        const preview = card.querySelector('.segment-preview');
        if (preview.dataset.selectionControlsWired === 'true') return;
        preview.dataset.selectionControlsWired = 'true';
        preview.addEventListener('timeupdate', () => {
            if (card.dataset.selectionPlaying === 'true' && preview.currentTime >= parseTime(card.querySelector('.end-time').value)) {
                preview.pause();
                preview.currentTime = parseTime(card.querySelector('.end-time').value);
                card.dataset.selectionPlaying = 'false';
                updatePreviewButtons(card, false);
            }
        });
        preview.addEventListener('pause', () => {
            if (card.dataset.selectionPlaying === 'true') {
                card.dataset.selectionPlaying = 'false';
                updatePreviewButtons(card, false);
            }
        });
    }

    function initializePreview(card) {
        const preview = card.querySelector('.segment-preview');
        wirePreviewControls(card);
        if (!preview.getAttribute('src')) return;
        preview.onloadedmetadata = () => {
            const duration = Math.floor(preview.duration);
            if (!Number.isFinite(duration) || duration <= 0) return;
            card.dataset.duration = String(duration);
            card.querySelector('.end-time').value = formatTime(duration);
            updatePreviewButtons(card, false);
            drawTimeline(card);
        };
        preview.load();
        const help = card.querySelector('.waveform-help');
        fetch(preview.src, { method: 'HEAD' }).then(response => {
            const size = Number(response.headers.get('content-length'));
            if (!response.ok || !size) throw new Error('Não foi possível verificar o tamanho do áudio.');
            if (size > 12 * 1024 * 1024) {
                help.textContent = 'Áudio longo: arraste na régua para selecionar o corte; a forma de onda detalhada não é gerada para evitar alto uso de memória.';
                return null;
            }
            return fetch(preview.src).then(audioResponse => audioResponse.ok ? audioResponse.blob() : null);
        }).then(blob => { if (blob) return loadWaveform(card, blob); })
            .catch(() => { help.textContent = 'Arraste na régua para selecionar o corte; não foi possível gerar a forma de onda detalhada.'; });
    }

    segments.addEventListener('change', async event => {
        if (!event.target.matches('input[type="file"]') || !event.target.files.length) return;
        const card = event.target.closest('.segment-card');
        const file = event.target.files[0];
        card.querySelector('.existing-file').value = '';
        if (card.__audioUrl) URL.revokeObjectURL(card.__audioUrl);
        card.__audioUrl = URL.createObjectURL(file);
        const preview = card.querySelector('.segment-preview');
        wirePreviewControls(card);
        preview.src = card.__audioUrl;
        preview.onloadedmetadata = () => {
            const duration = Math.floor(preview.duration);
            if (!Number.isFinite(duration) || duration <= 0) return;
            card.dataset.duration = String(duration);
            card.querySelector('.end-time').value = formatTime(duration);
            drawTimeline(card);
        };
        preview.load();
        await loadWaveform(card, file);
    });

    document.getElementById('audioEditorForm').addEventListener('submit', event => {
        const missingAudio = [...segments.querySelectorAll('.segment-card')].find(card =>
            !card.querySelector('input[type="file"]').files.length && !card.querySelector('.existing-file').value);
        if (missingAudio) {
            event.preventDefault();
            alert('Selecione um arquivo de áudio para cada trecho ou use o áudio original carregado.');
            missingAudio.querySelector('input[type="file"]').focus();
        }
    });

    segments.addEventListener('input', event => {
        if (!event.target.matches(timeInputs)) return;
        const card = event.target.closest('.segment-card');
        if (card.dataset.selectionPlaying === 'true') card.querySelector('.segment-preview').pause();
        drawTimeline(card);
    });

    segments.addEventListener('pointerdown', event => {
        const canvas = event.target.closest('.waveform-timeline');
        if (!canvas) return;
        const card = canvas.closest('.segment-card');
        const duration = Number(card.dataset.duration) || 0;
        if (!duration) return;
        const bounds = canvas.getBoundingClientRect();
        canvas.setPointerCapture(event.pointerId);
        canvas.__selectionAnchor = Math.max(0, Math.min(duration, (event.clientX - bounds.left) / bounds.width * duration));
        canvas.__selecting = true;
        canvas.__selectionCard = card;
        event.preventDefault();
    });

    segments.addEventListener('pointermove', event => {
        const canvas = event.target.closest('.waveform-timeline');
        if (!canvas || !canvas.__selecting) return;
        const bounds = canvas.getBoundingClientRect();
        const duration = Number(canvas.__selectionCard.dataset.duration) || 0;
        const current = Math.max(0, Math.min(duration, (event.clientX - bounds.left) / bounds.width * duration));
        setSelection(canvas.__selectionCard, canvas.__selectionAnchor, current);
    });

    segments.addEventListener('pointerup', event => {
        const canvas = event.target.closest('.waveform-timeline');
        if (canvas) canvas.__selecting = false;
    });
    segments.addEventListener('pointercancel', event => {
        const canvas = event.target.closest('.waveform-timeline');
        if (canvas) canvas.__selecting = false;
    });

    let draggedCard = null;
    segments.addEventListener('dragstart', event => {
        if (!event.target.closest('.drag-handle')) { event.preventDefault(); return; }
        draggedCard = event.target.closest('.segment-card');
        event.dataTransfer.effectAllowed = 'move';
    });
    segments.addEventListener('dragover', event => {
        if (event.target.closest('.segment-card')) event.preventDefault();
    });
    segments.addEventListener('drop', event => {
        const target = event.target.closest('.segment-card');
        if (!draggedCard || !target || target === draggedCard) return;
        event.preventDefault();
        const cards = [...segments.querySelectorAll('.segment-card')];
        segments.insertBefore(draggedCard, cards.indexOf(draggedCard) < cards.indexOf(target) ? target.nextElementSibling : target);
        draggedCard = null;
        renumberSegments();
    });
    segments.addEventListener('dragend', () => { draggedCard = null; });

    segments.addEventListener('click', event => {
        const card = event.target.closest('.segment-card');
        if (!card) return;
        if (event.target.closest('.play-selection')) {
            playSelection(card);
        } else if (event.target.closest('.stop-selection')) {
            card.querySelector('.segment-preview').pause();
            card.dataset.selectionPlaying = 'false';
            updatePreviewButtons(card, false);
        } else if (event.target.closest('.remove-segment')) {
            if (card.__audioUrl) URL.revokeObjectURL(card.__audioUrl);
            card.remove();
        } else if (event.target.closest('.move-up') && card.previousElementSibling) {
            segments.insertBefore(card, card.previousElementSibling);
        } else if (event.target.closest('.move-down') && card.nextElementSibling) {
            segments.insertBefore(card.nextElementSibling, card);
        }
        renumberSegments();
    });

    window.addEventListener('resize', renumberSegments);
    renumberSegments();
    segments.querySelectorAll('.segment-card').forEach(initializePreview);
})();
