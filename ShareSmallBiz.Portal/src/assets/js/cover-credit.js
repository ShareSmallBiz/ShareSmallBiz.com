// Keeps one photo credit in a post: the one for its current cover image.
// Only credits the editors added themselves (right-aligned "Photo by ... on Unsplash"
// paragraphs) are replaced, so a credit someone typed for another picture stays.
(function (root) {
    const escapeHtml = text => String(text ?? '').replace(/[&<>"']/g, c => `&#${c.charCodeAt(0)};`);

    const isCoverCredit = (attributes, inner) =>
        /text-align:\s*right/i.test(attributes) &&
        /^Photo by .+ on Unsplash$/i.test(inner.replace(/<[^>]*>/g, ' ').replace(/&nbsp;/g, ' ').replace(/\s+/g, ' ').trim());

    // credit is { name, profile }, or null when the new cover needs no credit
    function replaceCoverCredit(html, credit) {
        const content = String(html ?? '').replace(/<p\b([^>]*)>([\s\S]*?)<\/p>/gi,
            (paragraph, attributes, inner) => isCoverCredit(attributes, inner) ? '' : paragraph);
        if (!credit || !credit.name) return content;

        const name = escapeHtml(credit.name);
        const who = /^https:\/\//i.test(credit.profile || '')
            ? `<a href="${escapeHtml(credit.profile)}" target="_blank">${name}</a>`
            : name;
        return `${content}<p style="font-size: 12px; text-align: right;"><em>Photo by ${who} on <a href="https://unsplash.com" target="_blank">Unsplash</a></em></p>`;
    }

    // The credit for a photo from the media library, or null if it isn't from Unsplash
    function creditForMedia(media) {
        const match = /^Photo by (.+) on Unsplash$/i.exec((media && media.attribution) || '');
        if (!match) return null;
        let username;
        try { username = JSON.parse(media.storageMetadata || '{}').username; } catch { /* no profile link */ }
        return { name: match[1], profile: username ? `https://unsplash.com/@${encodeURIComponent(username)}` : null };
    }

    const api = { replaceCoverCredit, creditForMedia };
    if (typeof module === 'object' && module.exports) module.exports = api;
    else root.coverCredit = api;
})(this);
