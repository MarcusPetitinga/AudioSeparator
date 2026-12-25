// (() => {
//     const segments = document.getElementById('segments');
//     const template = document.getElementById('segmentTemplate');
//     const projectTimeline = document.getElementById('projectTimeline');
//     const timeInputs = '.start-time, .end-time, .project-start';

//     function invalidateMixPreview() {
//         const preview = document.getElementById('mixPreview');
//         if (!preview || preview.classList.contains('d-none')) return;
//         preview.classList.add('d-none');
//         document.getElementById('mixPreviewStale').classList.remove('d-none');
//     }

//     function formatTime(value) {
//         const seconds = Math.max(0, Math.floor(value));
//         return `${String(Math.floor(seconds / 3600)).padStart(2, '0')}:${String(Math.floor(seconds % 3600 / 60)).padStart(2, '0')}:${String(seconds % 60).padStart(2, '0')}`;
//     }

//     function parseTime(value) {
//         const parts = value.split(':').map(Number);
//         return parts.length === 3 && parts.every(Number.isFinite) ? parts[0] * 3600 + parts[1] * 60 + parts[2] : 0;
//     }

//     function drawProjectTimeline() {
//         if (!projectTimeline) return;
//         const bounds = projectTimeline.getBoundingClientRect();
//         if (!bounds.width) return;
//         const ratio = window.devicePixelRatio || 1;
//         const height = 176;
//         projectTimeline.width = Math.round(bounds.width * ratio);
//         projectTimeline.height = Math.round(height * ratio);
//         const context = projectTimeline.getContext('2d');
//         context.setTransform(ratio, 0, 0, ratio, 0, 0);
//         const cards = [...segments.querySelectorAll('.segment-card')];
//         const clipEnds = cards.map(card => parseTime(card.querySelector('.project-start').value) + Math.max(1, parseTime(card.querySelector('.end-time').value) - parseTime(card.querySelector('.start-time').value)));
//         const maxEnd = Math.max(60, ...clipEnds);
//         const scaleDuration = Math.min(7200, maxEnd);
//         const laneHeight = height / 4;
//         context.fillStyle = '#101820';
//         context.fillRect(0, 0, bounds.width, height);
//         for (let lane = 0; lane < 4; lane++) {
//             const y = lane * laneHeight;
//             context.fillStyle = lane % 2 ? '#202830' : '#26313a';
//             context.fillRect(0, y, bounds.width, laneHeight);
//             context.strokeStyle = '#58636d';
//             context.beginPath(); context.moveTo(0, y + laneHeight); context.lineTo(bounds.width, y + laneHeight); context.stroke();
//             context.fillStyle = '#d1dce3';
//             context.font = '12px Segoe UI';
//             context.fillText(`Faixa ${lane + 1}`, 6, y + 15);
//         }
//         cards.forEach((card, index) => {
//             const start = parseTime(card.querySelector('.project-start').value);
//             const sourceStart = parseTime(card.querySelector('.start-time').value);
//             const sourceEnd = parseTime(card.querySelector('.end-time').value);
//             const clipDuration = Math.max(1, sourceEnd - sourceStart);
//             const track = Math.max(1, Math.min(4, Number(card.querySelector('.track-number').value) || 1));
//             const x = start / scaleDuration * bounds.width;
//             const width = Math.max(4, clipDuration / scaleDuration * bounds.width);
//             const y = (track - 1) * laneHeight + 20;
//             context.fillStyle = card.dataset.silenced === 'true' ? '#b88424' : ['#00aab2', '#5a9bd4', '#78a85a', '#b37ac7'][index % 4];
//             context.fillRect(x, y, Math.max(4, Math.min(width, bounds.width - x)), laneHeight - 25);
//             context.fillStyle = '#fff';
//             context.font = '12px Segoe UI';
//             context.save();
//             context.beginPath(); context.rect(x, y, Math.max(0, bounds.width - x), laneHeight - 25); context.clip();
//             context.fillText(`Trecho ${index + 1} · ${formatTime(start)}`, x + 5, y + 17);
//             context.restore();
//         });
//     }

//     function drawTimeline(card) {
//         const canvas = card.querySelector('.waveform-timeline');
//         const bounds = canvas.getBoundingClientRect();
//         if (!bounds.width) return;
//         const ratio = window.devicePixelRatio || 1;
//         canvas.width = Math.round(bounds.width * ratio);
//         canvas.height = Math.round(92 * ratio);
//         const context = canvas.getContext('2d');
//         context.scale(ratio, ratio);
//         const width = bounds.width;
//         const height = 92;
//         const duration = Number(card.dataset.duration) || 0;
//         const start = duration ? Math.min(1, parseTime(card.querySelector('.start-time').value) / duration) * width : 0;
//         const end = duration ? Math.min(1, parseTime(card.querySelector('.end-time').value) / duration) * width : width;
//         context.fillStyle = '#202a32';
//         context.fillRect(0, 0, width, height);
//         context.fillStyle = '#00c4cc';
//         context.fillRect(start, 0, Math.max(0, end - start), height);
//         context.fillStyle = '#162027';
//         context.fillRect(0, 0, start, height);
//         context.fillRect(end, 0, width - end, height);
//         context.strokeStyle = '#d9ffff';
//         context.lineWidth = 1;
//         context.beginPath();
//         context.moveTo(start, 0); context.lineTo(start, height);
//         context.moveTo(end, 0); context.lineTo(end, height);
//         context.stroke();
//         const peaks = card.__waveformPeaks;
//         if (peaks) {
//             const step = width / peaks.length;
//             peaks.forEach((peak, index) => {
//                 const x = index * step;
//                 context.fillStyle = x >= start && x <= end ? '#003b42' : '#71818c';
//                 const barHeight = Math.max(2, peak * (height - 12));
//                 context.fillRect(x, (height - barHeight) / 2, Math.max(1, step - 1), barHeight);
//             });
//         }
//     }

//     function renumberSegments() {
//         [...segments.querySelectorAll('.segment-card')].forEach((card, index, cards) => {
//             card.querySelector('h3').textContent = `Trecho ${index + 1}`;
//             card.querySelector('input[type="file"]').name = `Segments[${index}].File`;
//             card.querySelector('.existing-file').name = `Segments[${index}].ExistingFileName`;
//             card.querySelector('.start-time').name = `Segments[${index}].StartTime`;
//             card.querySelector('.end-time').name = `Segments[${index}].EndTime`;
//             card.querySelector('.project-start').name = `Segments[${index}].TimelineStartTime`;
//             card.querySelector('.track-number').name = `Segments[${index}].TrackNumber`;
//             card.querySelector('.clip-volume').name = `Segments[${index}].VolumePercent`;
//             card.querySelector('.clip-volume').id = `volume-${index}`;
//             card.querySelector('.clip-volume').previousElementSibling.htmlFor = `volume-${index}`;
//             card.querySelector('.segment-preview').volume = Number(card.querySelector('.clip-volume').value) / 100;
//             card.querySelector('.silenced-input').name = `Segments[${index}].IsSilenced`;
//             card.querySelector('.remove-segment').disabled = cards.length === 1;
//             card.querySelector('.move-up').disabled = index === 0;
//             card.querySelector('.move-down').disabled = index === cards.length - 1;
//             updatePreviewButtons(card, card.dataset.selectionPlaying === 'true');
//             drawTimeline(card);
//         });
//         drawProjectTimeline();
//     }

//     function updatePreviewButtons(card, isPlaying) {
//         const hasPreview = Boolean(card.querySelector('.segment-preview').src);
//         const duration = Number(card.dataset.duration) || 0;
//         const start = parseTime(card.querySelector('.start-time').value);
//         const end = parseTime(card.querySelector('.end-time').value);
//         const clipStart = Number(card.dataset.clipStart) || 0;
//         const clipEnd = Number(card.dataset.clipEnd) || duration;
//         const validSelection = hasPreview && duration > 0 && start >= clipStart && end > start && end <= clipEnd;
//         card.querySelector('.play-selection').disabled = !validSelection;
//         card.querySelector('.stop-selection').disabled = !isPlaying;
//         card.querySelector('.split-selection').disabled = !validSelection;
//         card.querySelector('.silence-selection').disabled = !validSelection;
//         card.querySelector('.delete-selection').disabled = !validSelection;
//         card.dataset.silenced = card.querySelector('.silenced-input').value;
//         card.classList.toggle('border-warning', card.dataset.silenced === 'true');
//     }

//     async function playSelection(card) {
//         const preview = card.querySelector('.segment-preview');
//         const start = parseTime(card.querySelector('.start-time').value);
//         const end = parseTime(card.querySelector('.end-time').value);
//         const duration = Number(card.dataset.duration) || preview.duration;
//         if (!preview.src || !Number.isFinite(duration) || end <= start || end > duration) {
//             card.querySelector('.waveform-help').textContent = 'Escolha um trecho válido dentro da duração do áudio para ouvir a prévia.';
//             return;
//         }
//         preview.pause();
//         preview.currentTime = start;
//         try {
//             await preview.play();
//             card.dataset.selectionPlaying = 'true';
//             updatePreviewButtons(card, true);
//         } catch (error) {
//             card.querySelector('.waveform-help').textContent = `Não foi possível reproduzir o trecho: ${error.message}`;
//         }
//     }

//     function setSelection(card, first, second) {
//         const duration = Number(card.dataset.duration) || 0;
//         if (!duration) return;
//         invalidateMixPreview();
//         const preview = card.querySelector('.segment-preview');
//         if (card.dataset.selectionPlaying === 'true') preview.pause();
//         const lowerBound = Number(card.dataset.clipStart) || 0;
//         const upperBound = Number(card.dataset.clipEnd) || duration;
//         let start = Math.max(lowerBound, Math.min(upperBound, Math.floor(Math.min(first, second))));
//         let end = Math.max(lowerBound, Math.min(upperBound, Math.floor(Math.max(first, second))));
//         if (end <= start) {
//             start = Math.max(0, Math.min(duration - 1, start));
//             end = Math.min(duration, start + 1);
//         }
//         card.querySelector('.start-time').value = formatTime(start);
//         card.querySelector('.end-time').value = formatTime(end);
//         updatePreviewButtons(card, false);
//         drawTimeline(card);
//         drawProjectTimeline();
//     }

//     function nextProjectStart() {
//         return Math.max(0, ...[...segments.querySelectorAll('.segment-card')].map(card =>
//             parseTime(card.querySelector('.project-start').value) + Math.max(0, parseTime(card.querySelector('.end-time').value) - parseTime(card.querySelector('.start-time').value))));
//     }

//     function addEmptySegment(projectStart = nextProjectStart()) {
//         const card = template.content.firstElementChild.cloneNode(true);
//         card.querySelector('.project-start').value = formatTime(projectStart);
//         segments.appendChild(card);
//         renumberSegments();
//         return card;
//     }

//     document.getElementById('addSegment').addEventListener('click', () => { invalidateMixPreview(); addEmptySegment(); });

//     const audioLibraryModal = document.getElementById('audioLibraryModal');
//     const audioLibraryList = document.getElementById('audioLibraryList');

//     function addSavedAudio(entry) {
//         invalidateMixPreview();
//         const card = [...segments.querySelectorAll('.segment-card')].find(candidate =>
//             !candidate.querySelector('.existing-file').value && !candidate.querySelector('input[type="file"]').files.length) || addEmptySegment();
//         card.querySelector('.existing-file').value = entry.fileName;
//         card.querySelector('.segment-preview').src = entry.url;
//         initializePreview(card);
//         renumberSegments();
//         bootstrap.Modal.getOrCreateInstance(audioLibraryModal).hide();
//     }

//     async function refreshAudioLibrary() {
//         audioLibraryList.textContent = 'Carregando biblioteca...';
//         try {
//             const response = await fetch(audioLibraryModal.dataset.libraryUrl, { headers: { Accept: 'application/json' } });
//             if (!response.ok) throw new Error(`Falha ao carregar a biblioteca (${response.status}).`);
//             const entries = await response.json();
//             audioLibraryList.replaceChildren();
//             if (!entries.length) {
//                 audioLibraryList.textContent = 'Ainda não há áudios salvos.';
//                 return;
//             }

//             for (const entry of entries) {
//                 const row = document.createElement('div');
//                 row.className = 'border border-secondary rounded p-2';
//                 row.setAttribute('role', 'listitem');
//                 const title = document.createElement('div');
//                 title.className = 'fw-semibold mb-2';
//                 title.textContent = entry.name;
//                 const actions = document.createElement('div');
//                 actions.className = 'd-flex gap-2';
//                 const openButton = document.createElement('button');
//                 openButton.type = 'button';
//                 openButton.className = 'btn btn-sm btn-info';
//                 openButton.textContent = 'Adicionar ao editor';
//                 openButton.addEventListener('click', () => addSavedAudio(entry));
//                 const deleteButton = document.createElement('button');
//                 deleteButton.type = 'button';
//                 deleteButton.className = 'btn btn-sm btn-outline-danger';
//                 deleteButton.textContent = 'Excluir';
//                 deleteButton.disabled = [...segments.querySelectorAll('.existing-file')].some(input => input.value === entry.fileName);
//                 deleteButton.title = deleteButton.disabled ? 'Remova este áudio dos trechos antes de excluí-lo.' : 'Excluir este áudio salvo';
//                 deleteButton.addEventListener('click', async () => {
//                     if (!window.confirm(`Excluir "${entry.name}" da biblioteca?`)) return;
//                     try {
//                         const token = document.querySelector('#audioEditorForm input[name="__RequestVerificationToken"]')?.value;
//                         if (!token) throw new Error('Não foi possível validar a solicitação. Recarregue a página.');
//                         const body = new URLSearchParams({ fileName: entry.fileName, __RequestVerificationToken: token });
//                         const deleteResponse = await fetch(audioLibraryModal.dataset.deleteUrl, {
//                             method: 'POST',
//                             headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
//                             body
//                         });
//                         if (!deleteResponse.ok) {
//                             const responseBody = await deleteResponse.json().catch(() => null);
//                             throw new Error(responseBody?.detail || `Não foi possível excluir o áudio (${deleteResponse.status}).`);
//                         }
//                         row.remove();
//                         if (!audioLibraryList.querySelector('[role="listitem"]')) audioLibraryList.textContent = 'Ainda não há áudios salvos.';
//                     } catch (error) {
//                         const failure = document.createElement('div');
//                         failure.className = 'text-danger small mt-2';
//                         failure.setAttribute('role', 'alert');
//                         failure.textContent = error.message;
//                         row.append(failure);
//                     }
//                 });
//                 actions.append(openButton, deleteButton);
//                 row.append(title, actions);
//                 audioLibraryList.append(row);
//             }
//         } catch (error) {
//             audioLibraryList.textContent = `Não foi possível carregar a biblioteca: ${error.message}`;
//         }
//     }

//     audioLibraryModal.addEventListener('show.bs.modal', refreshAudioLibrary);

//     function cloneSegment(card, start, end, silenced, projectStart) {
//         const clone = template.content.firstElementChild.cloneNode(true);
//         const sourceFile = card.querySelector('input[type="file"]').files[0];
//         if (sourceFile) {
//             const transfer = new DataTransfer();
//             transfer.items.add(sourceFile);
//             clone.querySelector('input[type="file"]').files = transfer.files;
//             clone.__audioUrl = URL.createObjectURL(sourceFile);
//         }
//         clone.querySelector('.existing-file').value = card.querySelector('.existing-file').value;
//         clone.querySelector('.start-time').value = formatTime(start);
//         clone.querySelector('.end-time').value = formatTime(end);
//         clone.querySelector('.project-start').value = formatTime(projectStart);
//         clone.querySelector('.track-number').value = card.querySelector('.track-number').value;
//         clone.querySelector('.clip-volume').value = card.querySelector('.clip-volume').value;
//         clone.querySelector('.volume-value').textContent = `${clone.querySelector('.clip-volume').value}%`;
//         clone.querySelector('.silenced-input').value = silenced ? 'true' : 'false';
//         clone.dataset.duration = card.dataset.duration;
//         clone.dataset.clipStart = String(start);
//         clone.dataset.clipEnd = String(end);
//         clone.__waveformPeaks = card.__waveformPeaks;
//         const sourcePreview = card.querySelector('.segment-preview');
//         const preview = clone.querySelector('.segment-preview');
//         preview.src = clone.__audioUrl || sourcePreview.currentSrc || sourcePreview.src;
//         wirePreviewControls(clone);
//         preview.load();
//         return clone;
//     }

//     function replaceWithParts(card, parts) {
//         const insertionPoint = card.nextElementSibling;
//         const replacements = parts.map(part => cloneSegment(card, part.start, part.end, part.silenced, part.projectStart));
//         replacements.forEach(replacement => segments.insertBefore(replacement, insertionPoint));
//         if (card.__audioUrl) URL.revokeObjectURL(card.__audioUrl);
//         card.remove();
//         if (!segments.querySelector('.segment-card')) {
//             segments.appendChild(template.content.firstElementChild.cloneNode(true));
//         }
//         renumberSegments();
//     }

//     function selectionParts(card, includeSelected, silenceSelected) {
//         const clipStart = Number(card.dataset.clipStart) || 0;
//         const clipEnd = Number(card.dataset.clipEnd) || Number(card.dataset.duration) || 0;
//         const selectionStart = Math.max(clipStart, parseTime(card.querySelector('.start-time').value));
//         const selectionEnd = Math.min(clipEnd, parseTime(card.querySelector('.end-time').value));
//         const parts = [];
//         const timelineStart = parseTime(card.querySelector('.project-start').value);
//         const projectOffset = sourceTime => timelineStart + sourceTime - clipStart;
//         if (selectionStart > clipStart) parts.push({ start: clipStart, end: selectionStart, silenced: card.dataset.silenced === 'true', projectStart: projectOffset(clipStart) });
//         if (includeSelected && selectionEnd > selectionStart) parts.push({ start: selectionStart, end: selectionEnd, silenced: silenceSelected || card.dataset.silenced === 'true', projectStart: projectOffset(selectionStart) });
//         if (selectionEnd < clipEnd) parts.push({ start: selectionEnd, end: clipEnd, silenced: card.dataset.silenced === 'true', projectStart: projectOffset(selectionEnd) });
//         return parts;
//     }

//     async function loadWaveform(card, file) {
//         card.__waveformPeaks = null;
//         drawTimeline(card);
//         const help = card.querySelector('.waveform-help');
//         if (file.size > 12 * 1024 * 1024) {
//             help.textContent = 'Áudio longo: arraste na régua para selecionar o corte; a forma de onda detalhada não é gerada para evitar alto uso de memória.';
//             return;
//         }
//         if (!window.AudioContext) {
//             help.textContent = 'Arraste na régua para selecionar o corte; este navegador não oferece decodificação de forma de onda.';
//             return;
//         }
//         let audioContext;
//         try {
//             audioContext = new AudioContext();
//             const buffer = await audioContext.decodeAudioData(await file.arrayBuffer());
//             const channel = buffer.getChannelData(0);
//             const count = 900;
//             const stride = Math.max(1, Math.floor(channel.length / count));
//             card.__waveformPeaks = Array.from({ length: count }, (_, index) => {
//                 let peak = 0;
//                 for (let sample = index * stride; sample < Math.min(channel.length, (index + 1) * stride); sample++) peak = Math.max(peak, Math.abs(channel[sample]));
//                 return peak;
//             });
//             drawTimeline(card);
//         } catch {
//             card.__waveformPeaks = null;
//             help.textContent = 'A forma de onda detalhada não pôde ser decodificada; arraste na régua para selecionar o corte.';
//         } finally {
//             if (audioContext) await audioContext.close();
//         }
//     }

//     function wirePreviewControls(card) {
//         const preview = card.querySelector('.segment-preview');
//         if (preview.dataset.selectionControlsWired === 'true') return;
//         preview.dataset.selectionControlsWired = 'true';
//         preview.addEventListener('timeupdate', () => {
//             if (card.dataset.selectionPlaying === 'true' && preview.currentTime >= parseTime(card.querySelector('.end-time').value)) {
//                 preview.pause();
//                 preview.currentTime = parseTime(card.querySelector('.end-time').value);
//                 card.dataset.selectionPlaying = 'false';
//                 updatePreviewButtons(card, false);
//             }
//         });
//         preview.addEventListener('pause', () => {
//             if (card.dataset.selectionPlaying === 'true') {
//                 card.dataset.selectionPlaying = 'false';
//                 updatePreviewButtons(card, false);
//             }
//         });
//     }

//     function initializePreview(card) {
//         const preview = card.querySelector('.segment-preview');
//         wirePreviewControls(card);
//         if (!preview.getAttribute('src')) return;
//         preview.onloadedmetadata = () => {
//             const duration = Math.floor(preview.duration);
//             if (!Number.isFinite(duration) || duration <= 0) return;
//             card.dataset.duration = String(duration);
//             card.dataset.clipStart = '0';
//             card.dataset.clipEnd = String(duration);
//             card.querySelector('.end-time').value = formatTime(duration);
//             updatePreviewButtons(card, false);
//             drawTimeline(card);
//             drawProjectTimeline();
//         };
//         preview.load();
//         const help = card.querySelector('.waveform-help');
//         fetch(preview.src, { method: 'HEAD' }).then(response => {
//             const size = Number(response.headers.get('content-length'));
//             if (!response.ok || !size) throw new Error('Não foi possível verificar o tamanho do áudio.');
//             if (size > 12 * 1024 * 1024) {
//                 help.textContent = 'Áudio longo: arraste na régua para selecionar o corte; a forma de onda detalhada não é gerada para evitar alto uso de memória.';
//                 return null;
//             }
//             return fetch(preview.src).then(audioResponse => audioResponse.ok ? audioResponse.blob() : null);
//         }).then(blob => { if (blob) return loadWaveform(card, blob); })
//             .catch(() => { help.textContent = 'Arraste na régua para selecionar o corte; não foi possível gerar a forma de onda detalhada.'; });
//     }

//     segments.addEventListener('change', async event => {
//         if (!event.target.matches('input[type="file"]') || !event.target.files.length) return;
//         const card = event.target.closest('.segment-card');
//         const file = event.target.files[0];
//         card.querySelector('.existing-file').value = '';
//         if (card.__audioUrl) URL.revokeObjectURL(card.__audioUrl);
//         card.__audioUrl = URL.createObjectURL(file);
//         const preview = card.querySelector('.segment-preview');
//         wirePreviewControls(card);
//         preview.src = card.__audioUrl;
//         preview.onloadedmetadata = () => {
//             const duration = Math.floor(preview.duration);
//             if (!Number.isFinite(duration) || duration <= 0) return;
//             card.dataset.duration = String(duration);
//             card.dataset.clipStart = '0';
//             card.dataset.clipEnd = String(duration);
//             card.querySelector('.end-time').value = formatTime(duration);
//             updatePreviewButtons(card, false);
//             drawTimeline(card);
//             drawProjectTimeline();
//         };
//         preview.load();
//         await loadWaveform(card, file);
//     });

//     document.getElementById('audioEditorForm').addEventListener('submit', event => {
//         const missingAudio = [...segments.querySelectorAll('.segment-card')].find(card =>
//             !card.querySelector('input[type="file"]').files.length && !card.querySelector('.existing-file').value);
//         if (missingAudio) {
//             event.preventDefault();
//             alert('Selecione um arquivo de áudio para cada trecho ou use o áudio original carregado.');
//             missingAudio.querySelector('input[type="file"]').focus();
//         }
//     });

//     segments.addEventListener('input', event => {
//         invalidateMixPreview();
//         if (event.target.matches('.clip-volume')) {
//             event.target.closest('.segment-card').querySelector('.volume-value').textContent = `${event.target.value}%`;
//             const preview = event.target.closest('.segment-card').querySelector('.segment-preview');
//             preview.volume = Number(event.target.value) / 100;
//             return;
//         }
//         if (!event.target.matches(timeInputs)) return;
//         const card = event.target.closest('.segment-card');
//         if (card.dataset.selectionPlaying === 'true') card.querySelector('.segment-preview').pause();
//         updatePreviewButtons(card, false);
//         drawTimeline(card);
//         drawProjectTimeline();
//     });

//     segments.addEventListener('pointerdown', event => {
//         const canvas = event.target.closest('.waveform-timeline');
//         if (!canvas) return;
//         const card = canvas.closest('.segment-card');
//         const duration = Number(card.dataset.duration) || 0;
//         if (!duration) return;
//         const bounds = canvas.getBoundingClientRect();
//         canvas.setPointerCapture(event.pointerId);
//         canvas.__selectionAnchor = Math.max(0, Math.min(duration, (event.clientX - bounds.left) / bounds.width * duration));
//         canvas.__selecting = true;
//         canvas.__selectionCard = card;
//         event.preventDefault();
//     });

//     segments.addEventListener('pointermove', event => {
//         const canvas = event.target.closest('.waveform-timeline');
//         if (!canvas || !canvas.__selecting) return;
//         const bounds = canvas.getBoundingClientRect();
//         const duration = Number(canvas.__selectionCard.dataset.duration) || 0;
//         const current = Math.max(0, Math.min(duration, (event.clientX - bounds.left) / bounds.width * duration));
//         setSelection(canvas.__selectionCard, canvas.__selectionAnchor, current);
//     });

//     segments.addEventListener('pointerup', event => {
//         const canvas = event.target.closest('.waveform-timeline');
//         if (canvas) canvas.__selecting = false;
//     });
//     segments.addEventListener('pointercancel', event => {
//         const canvas = event.target.closest('.waveform-timeline');
//         if (canvas) canvas.__selecting = false;
//     });

//     let draggedCard = null;
//     segments.addEventListener('dragstart', event => {
//         if (!event.target.closest('.drag-handle')) { event.preventDefault(); return; }
//         draggedCard = event.target.closest('.segment-card');
//         event.dataTransfer.effectAllowed = 'move';
//     });
//     segments.addEventListener('dragover', event => {
//         if (event.target.closest('.segment-card')) event.preventDefault();
//     });
//     segments.addEventListener('drop', event => {
//         const target = event.target.closest('.segment-card');
//         if (!draggedCard || !target || target === draggedCard) return;
//         event.preventDefault();
//         const cards = [...segments.querySelectorAll('.segment-card')];
//         segments.insertBefore(draggedCard, cards.indexOf(draggedCard) < cards.indexOf(target) ? target.nextElementSibling : target);
//         draggedCard = null;
//         invalidateMixPreview();
//         renumberSegments();
//     });
//     segments.addEventListener('dragend', () => { draggedCard = null; });
//     segments.addEventListener('dragover', event => {
//         if ([...(event.dataTransfer?.types || [])].includes('Files')) event.preventDefault();
//     });
//     segments.addEventListener('drop', event => {
//         const files = [...(event.dataTransfer?.files || [])].filter(file => file.type.startsWith('audio/') || /\.(mp3|wav|flac|m4a|aac|ogg|opus|wma|mp4|mkv|webm)$/i.test(file.name));
//         if (!files.length) return;
//         event.preventDefault();
//         files.forEach(file => {
//             const card = addEmptySegment();
//             const transfer = new DataTransfer();
//             transfer.items.add(file);
//             card.querySelector('input[type="file"]').files = transfer.files;
//             card.querySelector('input[type="file"]').dispatchEvent(new Event('change', { bubbles: true }));
//         });
//     });

//     let timelineDrag = null;
//     projectTimeline?.addEventListener('pointerdown', event => {
//         const bounds = projectTimeline.getBoundingClientRect();
//         const width = bounds.width;
//         if (!width) return;
//         const cards = [...segments.querySelectorAll('.segment-card')];
//         const clipEnds = cards.map(card => parseTime(card.querySelector('.project-start').value) + Math.max(1, parseTime(card.querySelector('.end-time').value) - parseTime(card.querySelector('.start-time').value)));
//         const maxEnd = Math.min(7200, Math.max(60, ...clipEnds));
//         const pointerTime = Math.max(0, Math.min(maxEnd, (event.clientX - bounds.left) / width * maxEnd));
//         const pointerTrack = Math.max(1, Math.min(4, Math.floor((event.clientY - bounds.top) / bounds.height * 4) + 1));
//         const hit = cards.map(card => ({
//             card,
//             start: parseTime(card.querySelector('.project-start').value),
//             end: parseTime(card.querySelector('.project-start').value) + Math.max(1, parseTime(card.querySelector('.end-time').value) - parseTime(card.querySelector('.start-time').value)),
//             track: Number(card.querySelector('.track-number').value)
//         })).reverse().find(clip => clip.track === pointerTrack && pointerTime >= clip.start && pointerTime <= clip.end);
//         if (!hit) return;
//         timelineDrag = { card: hit.card, offset: pointerTime - hit.start, duration: hit.end - hit.start, maxEnd };
//         projectTimeline.setPointerCapture(event.pointerId);
//         projectTimeline.style.cursor = 'grabbing';
//         event.preventDefault();
//     });
//     projectTimeline?.addEventListener('pointermove', event => {
//         if (!timelineDrag) return;
//         const bounds = projectTimeline.getBoundingClientRect();
//         const pointerTime = (event.clientX - bounds.left) / bounds.width * timelineDrag.maxEnd;
//         const start = Math.max(0, Math.min(timelineDrag.maxEnd - timelineDrag.duration, pointerTime - timelineDrag.offset));
//         const track = Math.max(1, Math.min(4, Math.floor((event.clientY - bounds.top) / bounds.height * 4) + 1));
//         timelineDrag.card.querySelector('.project-start').value = formatTime(start);
//         timelineDrag.card.querySelector('.track-number').value = String(track);
//         drawProjectTimeline();
//     });
//     const stopTimelineDrag = () => {
//         if (!timelineDrag) return;
//         timelineDrag = null;
//         projectTimeline.style.cursor = 'grab';
//         invalidateMixPreview();
//         renumberSegments();
//     };
//     projectTimeline?.addEventListener('pointerup', stopTimelineDrag);
//     projectTimeline?.addEventListener('pointercancel', stopTimelineDrag);

//     segments.addEventListener('change', event => {
//         invalidateMixPreview();
//         if (event.target.matches('.track-number')) drawProjectTimeline();
//     });

//     segments.addEventListener('click', event => {
//         const card = event.target.closest('.segment-card');
//         if (!card) return;
//         if (event.target.closest('.split-selection, .silence-selection, .delete-selection, .remove-segment, .move-up, .move-down')) invalidateMixPreview();
//         if (event.target.closest('.play-selection')) {
//             playSelection(card);
//         } else if (event.target.closest('.stop-selection')) {
//             card.querySelector('.segment-preview').pause();
//             card.dataset.selectionPlaying = 'false';
//             updatePreviewButtons(card, false);
//         } else if (event.target.closest('.split-selection')) {
//             replaceWithParts(card, selectionParts(card, true, false));
//         } else if (event.target.closest('.silence-selection')) {
//             replaceWithParts(card, selectionParts(card, true, true));
//         } else if (event.target.closest('.delete-selection')) {
//             replaceWithParts(card, selectionParts(card, false, false));
//         } else if (event.target.closest('.remove-segment')) {
//             if (card.__audioUrl) URL.revokeObjectURL(card.__audioUrl);
//             card.remove();
//         } else if (event.target.closest('.move-up') && card.previousElementSibling) {
//             segments.insertBefore(card, card.previousElementSibling);
//         } else if (event.target.closest('.move-down') && card.nextElementSibling) {
//             segments.insertBefore(card.nextElementSibling, card);
//         }
//         renumberSegments();
//     });

//     window.addEventListener('resize', renumberSegments);
//     renumberSegments();
//     segments.querySelectorAll('.segment-card').forEach(initializePreview);
// })();


(() => {
    'use strict';

    const MAX_SEGMENTS = 100;
    const MAX_TRACKS = 20;
    const MAX_PROJECT_DURATION = 7200;
    const TIMELINE_LANE_HEIGHT = 32;
    const TIMELINE_HEIGHT = MAX_TRACKS * TIMELINE_LANE_HEIGHT;

    const segments = document.getElementById('segments');
    const template = document.getElementById('segmentTemplate');
    const projectTimeline = document.getElementById('projectTimeline');
    const timeInputs = '.start-time, .end-time, .project-start';

    if (!segments || !template || !projectTimeline) {
        console.error('Editor de áudio: elementos principais não encontrados.');
        return;
    }

    function getCards() {
        return [...segments.querySelectorAll('.segment-card')];
    }

    function showLimitMessage(message) {
        window.alert(message);
    }

    function canAddSegments(quantity = 1) {
        return getCards().length + quantity <= MAX_SEGMENTS;
    }

    function invalidateMixPreview() {
        const preview = document.getElementById('mixPreview');
        const stale = document.getElementById('mixPreviewStale');

        if (!preview || preview.classList.contains('d-none')) return;

        preview.classList.add('d-none');

        if (stale) {
            stale.classList.remove('d-none');
        }
    }

    function formatTime(value) {
        const seconds = Math.max(0, Math.floor(value));

        return `${String(Math.floor(seconds / 3600)).padStart(2, '0')}:${String(Math.floor(seconds % 3600 / 60)).padStart(2, '0')}:${String(seconds % 60).padStart(2, '0')}`;
    }

    function parseTime(value) {
        if (!value) return 0;

        const parts = value.split(':').map(Number);

        return parts.length === 3 && parts.every(Number.isFinite)
            ? parts[0] * 3600 + parts[1] * 60 + parts[2]
            : 0;
    }

    function getClipDuration(card) {
        const start = parseTime(card.querySelector('.start-time').value);
        const end = parseTime(card.querySelector('.end-time').value);

        return Math.max(1, end - start);
    }

    function getProjectEnd(card) {
        return parseTime(card.querySelector('.project-start').value) + getClipDuration(card);
    }

    function getTrackNumber(card) {
        const value = Number(card.querySelector('.track-number').value) || 1;

        return Math.max(1, Math.min(MAX_TRACKS, value));
    }

    function drawProjectTimeline() {
        if (!projectTimeline) return;

        const bounds = projectTimeline.getBoundingClientRect();

        if (!bounds.width) return;

        const ratio = window.devicePixelRatio || 1;
        const height = TIMELINE_HEIGHT;

        projectTimeline.width = Math.round(bounds.width * ratio);
        projectTimeline.height = Math.round(height * ratio);
        projectTimeline.style.height = `${height}px`;
        projectTimeline.style.cursor = 'grab';
        projectTimeline.style.touchAction = 'none';

        const context = projectTimeline.getContext('2d');

        context.setTransform(ratio, 0, 0, ratio, 0, 0);

        const cards = getCards();

        const clipEnds = cards.map(card => getProjectEnd(card));

        const maxEnd = Math.max(60, ...clipEnds);
        const scaleDuration = Math.min(MAX_PROJECT_DURATION, maxEnd);

        const laneHeight = height / MAX_TRACKS;

        context.fillStyle = '#101820';
        context.fillRect(0, 0, bounds.width, height);

        for (let lane = 0; lane < MAX_TRACKS; lane++) {
            const y = lane * laneHeight;

            context.fillStyle = lane % 2 ? '#202830' : '#26313a';
            context.fillRect(0, y, bounds.width, laneHeight);

            context.strokeStyle = '#58636d';
            context.lineWidth = 1;

            context.beginPath();
            context.moveTo(0, y + laneHeight);
            context.lineTo(bounds.width, y + laneHeight);
            context.stroke();

            context.fillStyle = '#d1dce3';
            context.font = '11px Segoe UI';
            context.fillText(`Faixa ${lane + 1}`, 6, y + 20);
        }

        const colors = [
            '#00aab2',
            '#5a9bd4',
            '#78a85a',
            '#b37ac7',
            '#d28b52',
            '#4eae91',
            '#c46c86',
            '#8c9ed8',
            '#b0a34e',
            '#5ca7b8'
        ];

        cards.forEach((card, index) => {
            const start = parseTime(card.querySelector('.project-start').value);
            const sourceStart = parseTime(card.querySelector('.start-time').value);
            const sourceEnd = parseTime(card.querySelector('.end-time').value);

            const clipDuration = Math.max(1, sourceEnd - sourceStart);
            const track = getTrackNumber(card);

            const x = start / scaleDuration * bounds.width;
            const width = clipDuration / scaleDuration * bounds.width;

            const y = (track - 1) * laneHeight + 4;
            const clipWidth = Math.max(4, Math.min(width, bounds.width - x));
            const clipHeight = laneHeight - 8;

            if (x >= bounds.width || clipWidth <= 0) return;

            context.fillStyle = card.dataset.silenced === 'true'
                ? '#b88424'
                : colors[index % colors.length];

            context.fillRect(x, y, clipWidth, clipHeight);

            context.fillStyle = '#ffffff';
            context.font = '11px Segoe UI';

            context.save();

            context.beginPath();
            context.rect(x, y, clipWidth, clipHeight);
            context.clip();

            context.fillText(
                `Trecho ${index + 1} · ${formatTime(start)}`,
                x + 5,
                y + 17
            );

            context.restore();
        });
    }

    function drawTimeline(card) {
        const canvas = card.querySelector('.waveform-timeline');

        if (!canvas) return;

        const bounds = canvas.getBoundingClientRect();

        if (!bounds.width) return;

        const ratio = window.devicePixelRatio || 1;

        canvas.width = Math.round(bounds.width * ratio);
        canvas.height = Math.round(92 * ratio);

        const context = canvas.getContext('2d');

        context.setTransform(ratio, 0, 0, ratio, 0, 0);

        const width = bounds.width;
        const height = 92;

        const duration = Number(card.dataset.duration) || 0;

        const start = duration
            ? Math.min(1, parseTime(card.querySelector('.start-time').value) / duration) * width
            : 0;

        const end = duration
            ? Math.min(1, parseTime(card.querySelector('.end-time').value) / duration) * width
            : width;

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
        context.moveTo(start, 0);
        context.lineTo(start, height);
        context.moveTo(end, 0);
        context.lineTo(end, height);
        context.stroke();

        const peaks = card.__waveformPeaks;

        if (peaks) {
            const step = width / peaks.length;

            peaks.forEach((peak, index) => {
                const x = index * step;

                context.fillStyle = x >= start && x <= end
                    ? '#003b42'
                    : '#71818c';

                const barHeight = Math.max(2, peak * (height - 12));

                context.fillRect(
                    x,
                    (height - barHeight) / 2,
                    Math.max(1, step - 1),
                    barHeight
                );
            });
        }
    }

    function renumberSegments() {
        const cards = getCards();

        cards.forEach((card, index) => {
            card.querySelector('h3').textContent = `Trecho ${index + 1}`;

            card.querySelector('input[type="file"]').name = `Segments[${index}].File`;
            card.querySelector('.existing-file').name = `Segments[${index}].ExistingFileName`;
            card.querySelector('.start-time').name = `Segments[${index}].StartTime`;
            card.querySelector('.end-time').name = `Segments[${index}].EndTime`;
            card.querySelector('.project-start').name = `Segments[${index}].TimelineStartTime`;
            card.querySelector('.track-number').name = `Segments[${index}].TrackNumber`;
            card.querySelector('.clip-volume').name = `Segments[${index}].VolumePercent`;

            card.querySelector('.clip-volume').id = `volume-${index}`;
            card.querySelector('.clip-volume').previousElementSibling.htmlFor = `volume-${index}`;

            card.querySelector('.segment-preview').volume =
                Number(card.querySelector('.clip-volume').value) / 100;

            card.querySelector('.silenced-input').name = `Segments[${index}].IsSilenced`;

            card.querySelector('.remove-segment').disabled = cards.length === 1;
            card.querySelector('.move-up').disabled = index === 0;
            card.querySelector('.move-down').disabled = index === cards.length - 1;

            updatePreviewButtons(card, card.dataset.selectionPlaying === 'true');

            drawTimeline(card);
        });

        drawProjectTimeline();
    }

    function updatePreviewButtons(card, isPlaying) {
        const preview = card.querySelector('.segment-preview');

        const hasPreview = Boolean(preview.src);
        const duration = Number(card.dataset.duration) || 0;

        const start = parseTime(card.querySelector('.start-time').value);
        const end = parseTime(card.querySelector('.end-time').value);

        const clipStart = Number(card.dataset.clipStart) || 0;
        const clipEnd = Number(card.dataset.clipEnd) || duration;

        const validSelection =
            hasPreview &&
            duration > 0 &&
            start >= clipStart &&
            end > start &&
            end <= clipEnd;

        card.querySelector('.play-selection').disabled = !validSelection;
        card.querySelector('.stop-selection').disabled = !isPlaying;
        card.querySelector('.split-selection').disabled = !validSelection;
        card.querySelector('.silence-selection').disabled = !validSelection;
        card.querySelector('.delete-selection').disabled = !validSelection;

        card.dataset.silenced = card.querySelector('.silenced-input').value;

        card.classList.toggle('border-warning', card.dataset.silenced === 'true');
    }

    async function playSelection(card) {
        const preview = card.querySelector('.segment-preview');

        const start = parseTime(card.querySelector('.start-time').value);
        const end = parseTime(card.querySelector('.end-time').value);

        const duration = Number(card.dataset.duration) || preview.duration;

        if (!preview.src || !Number.isFinite(duration) || end <= start || end > duration) {
            card.querySelector('.waveform-help').textContent =
                'Escolha um trecho válido dentro da duração do áudio para ouvir a prévia.';

            return;
        }

        preview.pause();
        preview.currentTime = start;

        try {
            await preview.play();

            card.dataset.selectionPlaying = 'true';

            updatePreviewButtons(card, true);
        } catch (error) {
            card.querySelector('.waveform-help').textContent =
                `Não foi possível reproduzir o trecho: ${error.message}`;
        }
    }

    function setSelection(card, first, second) {
        const duration = Number(card.dataset.duration) || 0;

        if (!duration) return;

        invalidateMixPreview();

        const preview = card.querySelector('.segment-preview');

        if (card.dataset.selectionPlaying === 'true') {
            preview.pause();
        }

        const lowerBound = Number(card.dataset.clipStart) || 0;
        const upperBound = Number(card.dataset.clipEnd) || duration;

        let start = Math.max(
            lowerBound,
            Math.min(upperBound, Math.floor(Math.min(first, second)))
        );

        let end = Math.max(
            lowerBound,
            Math.min(upperBound, Math.floor(Math.max(first, second)))
        );

        if (end <= start) {
            start = Math.max(0, Math.min(duration - 1, start));
            end = Math.min(duration, start + 1);
        }

        card.querySelector('.start-time').value = formatTime(start);
        card.querySelector('.end-time').value = formatTime(end);

        updatePreviewButtons(card, false);
        drawTimeline(card);
        drawProjectTimeline();
    }

    function nextProjectStart() {
        return Math.max(
            0,
            ...getCards().map(card => getProjectEnd(card))
        );
    }

    function addEmptySegment(projectStart = nextProjectStart()) {
        if (!canAddSegments()) {
            showLimitMessage(`O projeto permite no máximo ${MAX_SEGMENTS} trechos.`);
            return null;
        }

        const card = template.content.firstElementChild.cloneNode(true);

        card.querySelector('.project-start').value = formatTime(projectStart);

        segments.appendChild(card);

        renumberSegments();

        return card;
    }

    document.getElementById('addSegment')?.addEventListener('click', () => {
        invalidateMixPreview();
        addEmptySegment();
    });

    const audioLibraryModal = document.getElementById('audioLibraryModal');
    const audioLibraryList = document.getElementById('audioLibraryList');

    function addSavedAudio(entry) {
        invalidateMixPreview();

        let card = getCards().find(candidate =>
            !candidate.querySelector('.existing-file').value &&
            !candidate.querySelector('input[type="file"]').files.length
        );

        if (!card) {
            card = addEmptySegment();
        }

        if (!card) return;

        card.querySelector('.existing-file').value = entry.fileName;
        card.querySelector('.segment-preview').src = entry.url;

        initializePreview(card);
        renumberSegments();

        if (audioLibraryModal && window.bootstrap) {
            bootstrap.Modal.getOrCreateInstance(audioLibraryModal).hide();
        }
    }

    async function refreshAudioLibrary() {
        if (!audioLibraryList || !audioLibraryModal) return;

        audioLibraryList.textContent = 'Carregando biblioteca...';

        try {
            const response = await fetch(audioLibraryModal.dataset.libraryUrl, {
                headers: { Accept: 'application/json' }
            });

            if (!response.ok) {
                throw new Error(`Falha ao carregar a biblioteca (${response.status}).`);
            }

            const entries = await response.json();

            audioLibraryList.replaceChildren();

            if (!entries.length) {
                audioLibraryList.textContent = 'Ainda não há áudios salvos.';
                return;
            }

            for (const entry of entries) {
                const row = document.createElement('div');

                row.className = 'border border-secondary rounded p-2';
                row.setAttribute('role', 'listitem');

                const title = document.createElement('div');

                title.className = 'fw-semibold mb-2';
                title.textContent = entry.name;

                const actions = document.createElement('div');

                actions.className = 'd-flex gap-2';

                const openButton = document.createElement('button');

                openButton.type = 'button';
                openButton.className = 'btn btn-sm btn-info';
                openButton.textContent = 'Adicionar ao editor';

                openButton.addEventListener('click', () => addSavedAudio(entry));

                const deleteButton = document.createElement('button');

                deleteButton.type = 'button';
                deleteButton.className = 'btn btn-sm btn-outline-danger';
                deleteButton.textContent = 'Excluir';

                deleteButton.disabled = getCards().some(card =>
                    card.querySelector('.existing-file').value === entry.fileName
                );

                deleteButton.title = deleteButton.disabled
                    ? 'Remova este áudio dos trechos antes de excluí-lo.'
                    : 'Excluir este áudio salvo';

                deleteButton.addEventListener('click', async () => {
                    if (!window.confirm(`Excluir "${entry.name}" da biblioteca?`)) {
                        return;
                    }

                    try {
                        const token = document.querySelector(
                            '#audioEditorForm input[name="__RequestVerificationToken"]'
                        )?.value;

                        if (!token) {
                            throw new Error(
                                'Não foi possível validar a solicitação. Recarregue a página.'
                            );
                        }

                        const body = new URLSearchParams({
                            fileName: entry.fileName,
                            __RequestVerificationToken: token
                        });

                        const deleteResponse = await fetch(
                            audioLibraryModal.dataset.deleteUrl,
                            {
                                method: 'POST',
                                headers: {
                                    'Content-Type': 'application/x-www-form-urlencoded'
                                },
                                body
                            }
                        );

                        if (!deleteResponse.ok) {
                            const responseBody = await deleteResponse.json().catch(() => null);

                            throw new Error(
                                responseBody?.detail ||
                                `Não foi possível excluir o áudio (${deleteResponse.status}).`
                            );
                        }

                        row.remove();

                        if (!audioLibraryList.querySelector('[role="listitem"]')) {
                            audioLibraryList.textContent = 'Ainda não há áudios salvos.';
                        }
                    } catch (error) {
                        const failure = document.createElement('div');

                        failure.className = 'text-danger small mt-2';
                        failure.setAttribute('role', 'alert');
                        failure.textContent = error.message;

                        row.append(failure);
                    }
                });

                actions.append(openButton, deleteButton);
                row.append(title, actions);

                audioLibraryList.append(row);
            }
        } catch (error) {
            audioLibraryList.textContent =
                `Não foi possível carregar a biblioteca: ${error.message}`;
        }
    }

    audioLibraryModal?.addEventListener('show.bs.modal', refreshAudioLibrary);

    function cloneSegment(card, start, end, silenced, projectStart) {
        const clone = template.content.firstElementChild.cloneNode(true);

        const sourceFile = card.querySelector('input[type="file"]').files[0];

        if (sourceFile) {
            const transfer = new DataTransfer();

            transfer.items.add(sourceFile);

            clone.querySelector('input[type="file"]').files = transfer.files;

            clone.__audioUrl = URL.createObjectURL(sourceFile);
        }

        clone.querySelector('.existing-file').value =
            card.querySelector('.existing-file').value;

        clone.querySelector('.start-time').value = formatTime(start);
        clone.querySelector('.end-time').value = formatTime(end);
        clone.querySelector('.project-start').value = formatTime(projectStart);

        clone.querySelector('.track-number').value =
            card.querySelector('.track-number').value;

        clone.querySelector('.clip-volume').value =
            card.querySelector('.clip-volume').value;

        clone.querySelector('.volume-value').textContent =
            `${clone.querySelector('.clip-volume').value}%`;

        clone.querySelector('.silenced-input').value =
            silenced ? 'true' : 'false';

        clone.dataset.duration = card.dataset.duration;
        clone.dataset.clipStart = String(start);
        clone.dataset.clipEnd = String(end);

        clone.__waveformPeaks = card.__waveformPeaks;

        const sourcePreview = card.querySelector('.segment-preview');
        const preview = clone.querySelector('.segment-preview');

        preview.src = clone.__audioUrl || sourcePreview.currentSrc || sourcePreview.src;

        wirePreviewControls(clone);

        preview.load();

        return clone;
    }

    function replaceWithParts(card, parts) {
        const availableSlots = MAX_SEGMENTS - (getCards().length - 1);

        if (parts.length > availableSlots) {
            showLimitMessage(
                `Não é possível dividir este trecho. O projeto permite no máximo ${MAX_SEGMENTS} trechos.`
            );

            return;
        }

        const insertionPoint = card.nextElementSibling;

        const replacements = parts.map(part =>
            cloneSegment(
                card,
                part.start,
                part.end,
                part.silenced,
                part.projectStart
            )
        );

        replacements.forEach(replacement => {
            segments.insertBefore(replacement, insertionPoint);
        });

        if (card.__audioUrl) {
            URL.revokeObjectURL(card.__audioUrl);
        }

        card.remove();

        if (!segments.querySelector('.segment-card')) {
            segments.appendChild(template.content.firstElementChild.cloneNode(true));
        }

        renumberSegments();
    }

    function selectionParts(card, includeSelected, silenceSelected) {
        const clipStart = Number(card.dataset.clipStart) || 0;

        const clipEnd =
            Number(card.dataset.clipEnd) ||
            Number(card.dataset.duration) ||
            0;

        const selectionStart = Math.max(
            clipStart,
            parseTime(card.querySelector('.start-time').value)
        );

        const selectionEnd = Math.min(
            clipEnd,
            parseTime(card.querySelector('.end-time').value)
        );

        const parts = [];

        const timelineStart = parseTime(
            card.querySelector('.project-start').value
        );

        const projectOffset = sourceTime =>
            timelineStart + sourceTime - clipStart;

        if (selectionStart > clipStart) {
            parts.push({
                start: clipStart,
                end: selectionStart,
                silenced: card.dataset.silenced === 'true',
                projectStart: projectOffset(clipStart)
            });
        }

        if (includeSelected && selectionEnd > selectionStart) {
            parts.push({
                start: selectionStart,
                end: selectionEnd,
                silenced: silenceSelected || card.dataset.silenced === 'true',
                projectStart: projectOffset(selectionStart)
            });
        }

        if (selectionEnd < clipEnd) {
            parts.push({
                start: selectionEnd,
                end: clipEnd,
                silenced: card.dataset.silenced === 'true',
                projectStart: projectOffset(selectionEnd)
            });
        }

        return parts;
    }

    async function loadWaveform(card, file) {
        card.__waveformPeaks = null;

        drawTimeline(card);

        const help = card.querySelector('.waveform-help');

        if (file.size > 12 * 1024 * 1024) {
            help.textContent =
                'Áudio longo: arraste na régua para selecionar o corte; a forma de onda detalhada não é gerada para evitar alto uso de memória.';

            return;
        }

        if (!window.AudioContext) {
            help.textContent =
                'Arraste na régua para selecionar o corte; este navegador não oferece decodificação de forma de onda.';

            return;
        }

        let audioContext;

        try {
            audioContext = new AudioContext();

            const buffer = await audioContext.decodeAudioData(
                await file.arrayBuffer()
            );

            const channel = buffer.getChannelData(0);

            const count = 900;
            const stride = Math.max(1, Math.floor(channel.length / count));

            card.__waveformPeaks = Array.from(
                { length: count },
                (_, index) => {
                    let peak = 0;

                    for (
                        let sample = index * stride;
                        sample < Math.min(channel.length, (index + 1) * stride);
                        sample++
                    ) {
                        peak = Math.max(peak, Math.abs(channel[sample]));
                    }

                    return peak;
                }
            );

            drawTimeline(card);
        } catch {
            card.__waveformPeaks = null;

            help.textContent =
                'A forma de onda detalhada não pôde ser decodificada; arraste na régua para selecionar o corte.';
        } finally {
            if (audioContext) {
                await audioContext.close();
            }
        }
    }

    function wirePreviewControls(card) {
        const preview = card.querySelector('.segment-preview');

        if (preview.dataset.selectionControlsWired === 'true') {
            return;
        }

        preview.dataset.selectionControlsWired = 'true';

        preview.addEventListener('timeupdate', () => {
            if (
                card.dataset.selectionPlaying === 'true' &&
                preview.currentTime >= parseTime(card.querySelector('.end-time').value)
            ) {
                preview.pause();

                preview.currentTime = parseTime(
                    card.querySelector('.end-time').value
                );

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

        if (!preview.getAttribute('src')) {
            return;
        }

        preview.onloadedmetadata = () => {
            const duration = Math.floor(preview.duration);

            if (!Number.isFinite(duration) || duration <= 0) {
                return;
            }

            card.dataset.duration = String(duration);
            card.dataset.clipStart = '0';
            card.dataset.clipEnd = String(duration);

            card.querySelector('.end-time').value = formatTime(duration);

            updatePreviewButtons(card, false);
            drawTimeline(card);
            drawProjectTimeline();
        };

        preview.load();

        const help = card.querySelector('.waveform-help');

        fetch(preview.src, { method: 'HEAD' })
            .then(response => {
                const size = Number(response.headers.get('content-length'));

                if (!response.ok || !size) {
                    throw new Error('Não foi possível verificar o tamanho do áudio.');
                }

                if (size > 12 * 1024 * 1024) {
                    help.textContent =
                        'Áudio longo: arraste na régua para selecionar o corte; a forma de onda detalhada não é gerada para evitar alto uso de memória.';

                    return null;
                }

                return fetch(preview.src).then(audioResponse =>
                    audioResponse.ok ? audioResponse.blob() : null
                );
            })
            .then(blob => {
                if (blob) {
                    return loadWaveform(card, blob);
                }
            })
            .catch(() => {
                help.textContent =
                    'Arraste na régua para selecionar o corte; não foi possível gerar a forma de onda detalhada.';
            });
    }

    segments.addEventListener('change', async event => {
        if (
            !event.target.matches('input[type="file"]') ||
            !event.target.files.length
        ) {
            return;
        }

        const card = event.target.closest('.segment-card');
        const file = event.target.files[0];

        card.querySelector('.existing-file').value = '';

        if (card.__audioUrl) {
            URL.revokeObjectURL(card.__audioUrl);
        }

        card.__audioUrl = URL.createObjectURL(file);

        const preview = card.querySelector('.segment-preview');

        wirePreviewControls(card);

        preview.src = card.__audioUrl;

        preview.onloadedmetadata = () => {
            const duration = Math.floor(preview.duration);

            if (!Number.isFinite(duration) || duration <= 0) {
                return;
            }

            card.dataset.duration = String(duration);
            card.dataset.clipStart = '0';
            card.dataset.clipEnd = String(duration);

            card.querySelector('.end-time').value = formatTime(duration);

            updatePreviewButtons(card, false);
            drawTimeline(card);
            drawProjectTimeline();
        };

        preview.load();

        await loadWaveform(card, file);

        invalidateMixPreview();
    });

    document.getElementById('audioEditorForm')?.addEventListener('submit', event => {
        const cards = getCards();

        if (cards.length > MAX_SEGMENTS) {
            event.preventDefault();

            showLimitMessage(
                `O projeto permite no máximo ${MAX_SEGMENTS} trechos.`
            );

            return;
        }

        const missingAudio = cards.find(card =>
            !card.querySelector('input[type="file"]').files.length &&
            !card.querySelector('.existing-file').value
        );

        if (missingAudio) {
            event.preventDefault();

            alert(
                'Selecione um arquivo de áudio para cada trecho ou use o áudio original carregado.'
            );

            missingAudio.querySelector('input[type="file"]').focus();

            return;
        }

        const invalidTrack = cards.find(card => {
            const track = Number(card.querySelector('.track-number').value);

            return !Number.isInteger(track) || track < 1 || track > MAX_TRACKS;
        });

        if (invalidTrack) {
            event.preventDefault();

            showLimitMessage(
                `As faixas devem estar entre 1 e ${MAX_TRACKS}.`
            );

            invalidTrack.querySelector('.track-number').focus();
        }
    });

    segments.addEventListener('input', event => {
        invalidateMixPreview();

        if (event.target.matches('.clip-volume')) {
            const card = event.target.closest('.segment-card');

            card.querySelector('.volume-value').textContent =
                `${event.target.value}%`;

            const preview = card.querySelector('.segment-preview');

            preview.volume = Number(event.target.value) / 100;

            return;
        }

        if (!event.target.matches(timeInputs)) {
            return;
        }

        const card = event.target.closest('.segment-card');

        if (card.dataset.selectionPlaying === 'true') {
            card.querySelector('.segment-preview').pause();
        }

        updatePreviewButtons(card, false);

        drawTimeline(card);
        drawProjectTimeline();
    });

    segments.addEventListener('pointerdown', event => {
        const canvas = event.target.closest('.waveform-timeline');

        if (!canvas) return;

        const card = canvas.closest('.segment-card');

        const duration = Number(card.dataset.duration) || 0;

        if (!duration) return;

        const bounds = canvas.getBoundingClientRect();

        canvas.setPointerCapture(event.pointerId);

        canvas.__selectionAnchor = Math.max(
            0,
            Math.min(
                duration,
                (event.clientX - bounds.left) / bounds.width * duration
            )
        );

        canvas.__selecting = true;
        canvas.__selectionCard = card;

        event.preventDefault();
    });

    segments.addEventListener('pointermove', event => {
        const canvas = event.target.closest('.waveform-timeline');

        if (!canvas || !canvas.__selecting) return;

        const bounds = canvas.getBoundingClientRect();

        const duration = Number(canvas.__selectionCard.dataset.duration) || 0;

        const current = Math.max(
            0,
            Math.min(
                duration,
                (event.clientX - bounds.left) / bounds.width * duration
            )
        );

        setSelection(
            canvas.__selectionCard,
            canvas.__selectionAnchor,
            current
        );
    });

    segments.addEventListener('pointerup', event => {
        const canvas = event.target.closest('.waveform-timeline');

        if (canvas) {
            canvas.__selecting = false;
        }
    });

    segments.addEventListener('pointercancel', event => {
        const canvas = event.target.closest('.waveform-timeline');

        if (canvas) {
            canvas.__selecting = false;
        }
    });

    let draggedCard = null;

    segments.addEventListener('dragstart', event => {
        if (!event.target.closest('.drag-handle')) {
            event.preventDefault();
            return;
        }

        draggedCard = event.target.closest('.segment-card');

        event.dataTransfer.effectAllowed = 'move';
    });

    segments.addEventListener('dragover', event => {
        if (event.target.closest('.segment-card')) {
            event.preventDefault();
        }
    });

    segments.addEventListener('drop', event => {
        const target = event.target.closest('.segment-card');

        if (!draggedCard || !target || target === draggedCard) {
            return;
        }

        event.preventDefault();

        const cards = getCards();

        segments.insertBefore(
            draggedCard,
            cards.indexOf(draggedCard) < cards.indexOf(target)
                ? target.nextElementSibling
                : target
        );

        draggedCard = null;

        invalidateMixPreview();
        renumberSegments();
    });

    segments.addEventListener('dragend', () => {
        draggedCard = null;
    });

    segments.addEventListener('dragover', event => {
        if ([...(event.dataTransfer?.types || [])].includes('Files')) {
            event.preventDefault();
        }
    });

    segments.addEventListener('drop', event => {
        const files = [
            ...(event.dataTransfer?.files || [])
        ].filter(file =>
            file.type.startsWith('audio/') ||
            /\.(mp3|wav|flac|m4a|aac|ogg|opus|wma|mp4|mkv|webm)$/i.test(file.name)
        );

        if (!files.length) return;

        event.preventDefault();

        const availableSlots = MAX_SEGMENTS - getCards().length;

        if (availableSlots <= 0) {
            showLimitMessage(
                `O projeto já atingiu o limite de ${MAX_SEGMENTS} trechos.`
            );

            return;
        }

        const filesToAdd = files.slice(0, availableSlots);

        if (files.length > availableSlots) {
            showLimitMessage(
                `Foram adicionados apenas ${availableSlots} arquivo(s), pois o limite é de ${MAX_SEGMENTS} trechos.`
            );
        }

        filesToAdd.forEach(file => {
            const card = addEmptySegment();

            if (!card) return;

            const transfer = new DataTransfer();

            transfer.items.add(file);

            const input = card.querySelector('input[type="file"]');

            input.files = transfer.files;

            input.dispatchEvent(
                new Event('change', { bubbles: true })
            );
        });
    });

    let timelineDrag = null;

    projectTimeline.addEventListener('pointerdown', event => {
        const bounds = projectTimeline.getBoundingClientRect();

        const width = bounds.width;

        if (!width || !bounds.height) return;

        const cards = getCards();

        const clipEnds = cards.map(card => getProjectEnd(card));

        const maxEnd = Math.min(
            MAX_PROJECT_DURATION,
            Math.max(60, ...clipEnds)
        );

        const pointerTime = Math.max(
            0,
            Math.min(
                maxEnd,
                (event.clientX - bounds.left) / width * maxEnd
            )
        );

        const pointerTrack = Math.max(
            1,
            Math.min(
                MAX_TRACKS,
                Math.floor(
                    (event.clientY - bounds.top) / bounds.height * MAX_TRACKS
                ) + 1
            )
        );

        const hit = cards.map(card => ({
            card,
            start: parseTime(card.querySelector('.project-start').value),
            end: getProjectEnd(card),
            track: getTrackNumber(card)
        })).reverse().find(clip =>
            clip.track === pointerTrack &&
            pointerTime >= clip.start &&
            pointerTime <= clip.end
        );

        if (!hit) return;

        timelineDrag = {
            card: hit.card,
            offset: pointerTime - hit.start,
            duration: hit.end - hit.start,
            maxEnd
        };

        projectTimeline.setPointerCapture(event.pointerId);

        projectTimeline.style.cursor = 'grabbing';

        event.preventDefault();
    });

    projectTimeline.addEventListener('pointermove', event => {
        if (!timelineDrag) return;

        const bounds = projectTimeline.getBoundingClientRect();

        const pointerTime =
            (event.clientX - bounds.left) / bounds.width * timelineDrag.maxEnd;

        const start = Math.max(
            0,
            Math.min(
                timelineDrag.maxEnd - timelineDrag.duration,
                pointerTime - timelineDrag.offset
            )
        );

        const track = Math.max(
            1,
            Math.min(
                MAX_TRACKS,
                Math.floor(
                    (event.clientY - bounds.top) / bounds.height * MAX_TRACKS
                ) + 1
            )
        );

        timelineDrag.card.querySelector('.project-start').value =
            formatTime(start);

        timelineDrag.card.querySelector('.track-number').value =
            String(track);

        drawProjectTimeline();
    });

    const stopTimelineDrag = () => {
        if (!timelineDrag) return;

        timelineDrag = null;

        projectTimeline.style.cursor = 'grab';

        invalidateMixPreview();

        renumberSegments();
    };

    projectTimeline.addEventListener('pointerup', stopTimelineDrag);
    projectTimeline.addEventListener('pointercancel', stopTimelineDrag);

    segments.addEventListener('change', event => {
        invalidateMixPreview();

        if (event.target.matches('.track-number')) {
            const value = Number(event.target.value);

            if (!Number.isInteger(value) || value < 1 || value > MAX_TRACKS) {
                event.target.value = '1';

                showLimitMessage(
                    `Informe uma faixa entre 1 e ${MAX_TRACKS}.`
                );
            }

            drawProjectTimeline();
        }
    });

    segments.addEventListener('click', event => {
        const card = event.target.closest('.segment-card');

        if (!card) return;

        if (event.target.closest(
            '.split-selection, .silence-selection, .delete-selection, .remove-segment, .move-up, .move-down'
        )) {
            invalidateMixPreview();
        }

        if (event.target.closest('.play-selection')) {
            playSelection(card);
        } else if (event.target.closest('.stop-selection')) {
            card.querySelector('.segment-preview').pause();

            card.dataset.selectionPlaying = 'false';

            updatePreviewButtons(card, false);
        } else if (event.target.closest('.split-selection')) {
            replaceWithParts(
                card,
                selectionParts(card, true, false)
            );
        } else if (event.target.closest('.silence-selection')) {
            replaceWithParts(
                card,
                selectionParts(card, true, true)
            );
        } else if (event.target.closest('.delete-selection')) {
            replaceWithParts(
                card,
                selectionParts(card, false, false)
            );
        } else if (event.target.closest('.remove-segment')) {
            if (card.__audioUrl) {
                URL.revokeObjectURL(card.__audioUrl);
            }

            card.remove();
        } else if (
            event.target.closest('.move-up') &&
            card.previousElementSibling
        ) {
            segments.insertBefore(card, card.previousElementSibling);
        } else if (
            event.target.closest('.move-down') &&
            card.nextElementSibling
        ) {
            segments.insertBefore(card.nextElementSibling, card);
        }

        renumberSegments();
    });

    window.addEventListener('resize', () => {
        renumberSegments();
    });

    renumberSegments();

    getCards().forEach(initializePreview);
})();
