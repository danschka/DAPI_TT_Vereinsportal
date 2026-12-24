window.portalLightbox = {
    show(dialog) {
        if (!dialog.open) dialog.showModal();
        dialog.onclick = e => { if (e.target === dialog) dialog.close(); };
    },
    close(dialog) { dialog.close(); }
};

(() => {
    const key = 'tt-consent';
    let fallback, allowed = false;
    const panel = () => document.getElementById('cookie-panel');
    function read() {
        const root = panel();
        if (!root) return null;
        let item = fallback;
        if (!item) { try { item = JSON.parse(localStorage.getItem(key)); } catch {} }
        const age = Date.now() - item?.time;
        return item?.version === root.dataset.version && typeof item.media === 'boolean' &&
            age >= 0 && age < Number(root.dataset.days)*86400000 ? item : null;
    }
    function edit(details) {
        const root = panel();
        root.hidden = false;
        document.getElementById('cookie-options').hidden = !details;
        document.getElementById('cookie-media').checked = read()?.media === true;
        root.querySelector('[data-choice="save"]').hidden = !details;
        root.querySelector('[data-choice="edit"]').hidden = details;
        if (details) document.getElementById('cookie-title').focus();
    }
    function apply() {
        const root = panel();
        if (!root) return;
        const choice = read();
        const revoke = allowed && !choice?.media;
        allowed = !!choice?.media;
        if (!choice) edit(false); else root.hidden = true;
        document.querySelectorAll('[data-external-src]').forEach(node => {
            if (node.tagName === 'IFRAME') {
                node.hidden = !allowed;
                node.parentElement.querySelector('[data-map-prompt]').hidden = allowed;
            }
            if (allowed) node.src = node.dataset.externalSrc;
            else if (node.tagName === 'IMG') node.src = '/vereinslogo.png';
            else node.removeAttribute('src');
        });
        if (revoke && document.querySelector('.tv-screen')) location.reload();
    }
    window.portalConsent = {
        allowPlayer() {
            if (read()?.media) return true;
            edit(true);
            return false;
        }
    };
    document.addEventListener('click', e => {
        if (e.target.closest('[data-cookie-open]')) {
            e.preventDefault();
            edit(true);
        }
        const action = e.target.closest('[data-choice]')?.dataset.choice;
        if (!action) return;
        if (action === 'edit') { edit(true); return; }
        fallback = {media: action === 'all' || (action === 'save' && document.getElementById('cookie-media').checked),
                    time: Date.now(),version:panel().dataset.version};
        try { localStorage.setItem(key,JSON.stringify(fallback)); fallback=null; }
        catch { try { localStorage.removeItem(key); } catch {} }
        apply();
    });
    window.addEventListener('storage',e=>{ if (!e.key || e.key===key) {fallback=null;apply();} });
    document.addEventListener('DOMContentLoaded',()=>{
        Blazor.addEventListener('enhancedload',apply);
        apply();
    });
    setInterval(()=>{if (panel()?.hidden && !read()) apply();},60000);
    document.addEventListener('click', e => {
        const bell=document.querySelector('.notice-bell[open]');
        if (bell && (!bell.contains(e.target) || e.target.closest('a'))) bell.open=false;
    });
    document.addEventListener('keydown',e=>{
        if(e.key==='Escape') document.querySelectorAll('.notice-bell[open]').forEach(b=>b.open=false);
    });
})();

window.memberStep=()=>document.getElementById('request-step')?.focus();
window.memberSubmit=async ticket=>{
    const form=document.getElementById('member-submit');
    const data=new FormData(form);
    data.set('ticket',ticket);
    const response=await fetch(form.action,{method:'POST',body:data,redirect:'error'});
    if (!response.ok) throw new Error(response.status===429?'rate-limit':response.status===400?'expired':'failed');
    return await response.json();
};
