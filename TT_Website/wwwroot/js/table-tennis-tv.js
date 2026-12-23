import Hls from '../lib/hls/hls.light.mjs';

const players = new WeakMap();

export function stop(video) {
    if (!video) return;
    const state = players.get(video);
    if (state) {
        state.hls?.destroy();
        video.removeEventListener('error', state.onError);
        state.observer.disconnect();
        state.message.remove();
        players.delete(video);
    }
    video.pause();
    video.removeAttribute('src');
    video.load();
}

export function attach(video, url) {
    stop(video);
    const message = document.createElement('p');
    message.setAttribute('role', 'alert');
    message.className = 'alert alert-warning mt-3';
    message.hidden = true;
    video.parentElement.after(message);
    const fail = () => {
        message.textContent = 'Die Hallenkamera ist nicht erreichbar oder das Videoformat wird nicht unterstützt. Bitte lade den Player erneut oder öffne die Quelle direkt.';
        message.hidden = false;
    };
    // Release resources even when Blazor navigation removes the player first.
    const observer = new MutationObserver(() => { if (!video.isConnected) stop(video); });
    observer.observe(document.body, { childList: true, subtree: true });
    const state = { hls: null, message, observer, onError: fail };
    players.set(video, state);
    video.addEventListener('error', fail);
    if (video.canPlayType('application/vnd.apple.mpegurl')) {
        video.src = url;
    } else if (Hls.isSupported()) {
        const hls = new Hls();
        state.hls = hls;
        hls.on(Hls.Events.ERROR, (_event, data) => {
            if (data.fatal) { hls.destroy(); state.hls = null; fail(); }
        });
        hls.loadSource(url);
        hls.attachMedia(video);
    } else {
        stop(video);
        return 'Dieser Browser unterstützt den Kamera-Stream nicht. Bitte verwende einen aktuellen Browser oder öffne die Quelle direkt.';
    }
    return null;
}
