// Quote, flyer and business plan maker. Everything typed stays in this page,
// except the boxes marked data-ai, which the AI button sends to the chat service with the public profile details.
(function () {
    'use strict';
    const { hub: hubUrl, about } = document.currentScript.dataset;
    const $ = id => document.getElementById(id);
    const kind = document.querySelector('[data-document]').dataset.document;
    const fields = () => document.querySelectorAll('[data-field]');
    const money = cents => (cents / 100).toLocaleString('en-US', { style: 'currency', currency: 'USD' });
    let changed = false;

    function add(parent, tag, text, className) {
        const element = document.createElement(tag);
        if (text !== undefined) element.textContent = text;
        if (className) element.className = className;
        parent.append(element);
        return element;
    }

    // Whole numbers of thousandths or cents, so sums have no floating point errors. Blank is 0, nonsense is NaN.
    function units(text, places) {
        const clean = text.replace(/[\s$,%]/g, '');
        if (!clean) return 0;
        return /^(\d+\.?\d*|\.\d+)$/.test(clean) ? Math.round(Number(clean + 'e' + places)) : NaN;
    }
    function readNumber(input, places) {
        const value = units(input.value, places);
        input.classList.toggle('is-invalid', Number.isNaN(value));
        input.setAttribute('aria-invalid', Number.isNaN(value));
        return Number.isNaN(value) ? 0 : value;
    }

    function shown(field) {
        const text = field.value.trim();
        if (field.type !== 'date' || !text) return text;
        const [year, month, day] = text.split('-').map(Number);
        return new Date(year, month - 1, day).toLocaleDateString('en-US', { year: 'numeric', month: 'long', day: 'numeric' });
    }

    function row(parent, cells, tag) {
        const tr = add(parent, 'tr');
        cells.forEach((text, i) => add(tr, tag || 'td', text, i ? 'num' : ''));
        return tr;
    }

    // -- Quote
    function addLine() {
        const line = add($('lines'), 'div', undefined, 'row g-2 mb-3 align-items-end');
        line.innerHTML = '<div class="col-12"><label class="form-label small mb-1">Item</label><input class="form-control" maxlength="150"></div>' +
            '<div class="col-3"><label class="form-label small mb-1">Qty</label><input class="form-control" inputmode="decimal" maxlength="9" value="1"></div>' +
            '<div class="col-6"><label class="form-label small mb-1">Price each</label><input class="form-control" inputmode="decimal" maxlength="12"></div>' +
            '<div class="col-3"><button type="button" class="btn btn-outline-danger w-100" aria-label="Remove this line"><i class="bi bi-trash" aria-hidden="true"></i></button></div>';
        line.querySelectorAll('label').forEach(label => {
            const input = label.nextElementSibling;
            input.id = 'line' + (addLine.next = (addLine.next || 0) + 1);
            label.htmlFor = input.id;
        });
        line.querySelector('button').addEventListener('click', () => { line.remove(); update(); $('addLine').focus(); });
        return line;
    }

    function updateQuote() {
        const invoice = $('kind').value === 'Invoice';
        $('untilLabel').textContent = $('untilText').textContent = invoice ? 'Due' : 'Good until';
        $('lineRows').replaceChildren();
        $('totals').replaceChildren();
        let subtotal = 0;
        for (const line of $('lines').children) {
            const [item, quantity, price] = line.querySelectorAll('input');
            const thousandths = readNumber(quantity, 3), cents = readNumber(price, 2);
            const amount = Math.round(thousandths * cents / 1000);
            subtotal += amount;
            if (item.value.trim() || cents)
                row($('lineRows'), [item.value.trim(), String(thousandths / 1000), money(cents), money(amount)]);
        }
        const rate = readNumber($('tax'), 3), tax = Math.round(subtotal * rate / 100000);
        const total = (label, cents) => { const tr = row($('totals'), [label, money(cents)], 'th'); tr.firstChild.colSpan = 3; tr.firstChild.className = 'num'; };
        if (rate) {
            total('Subtotal', subtotal);
            total('Tax (' + rate / 1000 + '%)', tax);
        }
        total(invoice ? 'Total due' : 'Total', subtotal + tax);
    }

    // -- Flyer
    function updateFlyer() {
        $('flyer').style.setProperty('--flyer', $('color').value);
        $('code').classList.toggle('d-none', !$('showCode').checked);
    }

    // -- Plan
    function updatePlan() {
        const [startup, sales, direct, fixed] = ['startup', 'sales', 'direct', 'fixed'].map(id => readNumber($(id), 2));
        $('money').classList.toggle('d-none', !(startup || sales || direct || fixed));
        const profit = sales - direct - fixed, rows = $('moneyRows');
        rows.replaceChildren();
        const minus = cents => cents < 0 ? '-' + money(-cents) : money(cents);
        row(rows, ['Cost to get started', money(startup)]);
        row(rows, ['Monthly sales', money(sales)]);
        row(rows, ['Monthly materials and labor', money(direct)]);
        row(rows, ['Monthly fixed costs', money(fixed)]);
        row(rows, [profit < 0 ? 'Monthly loss' : 'Monthly profit', minus(profit)]);
        row(rows, ['Over 12 months, after the cost to get started', minus(profit * 12 - startup)]);
        if (sales > direct && fixed) row(rows, ['Monthly sales needed to cover costs', money(Math.ceil(fixed * sales / (sales - direct)))]);
        if (startup && profit > 0) {
            const months = Math.ceil(startup / profit);
            row(rows, ['Time to earn back the cost to get started', months + (months === 1 ? ' month' : ' months')]);
        }
    }

    function update() {
        const values = {};
        fields().forEach(field => { values[field.id] = shown(field); });
        document.querySelectorAll('[data-out]').forEach(out => {
            out.textContent = values[out.dataset.out] || out.dataset.empty || '';
            out.classList.toggle('d-none', !out.textContent);
        });
        document.querySelectorAll('[data-when]').forEach(part => part.classList.toggle('d-none', !values[part.dataset.when]));
        document.querySelectorAll('[data-list]').forEach(list => {
            list.replaceChildren();
            values[list.dataset.list].split('\n').map(line => line.replace(/^\s*[-*\u2022]\s*/, '').trim()).filter(Boolean)
                .forEach(line => add(list, 'li', line));
        });
        ({ quote: updateQuote, flyer: updateFlyer, plan: updatePlan })[kind]();
    }

    // -- AI wording
    const jobs = {
        quote: 'Rewrite the rough notes from a small business owner for a customer quote.',
        flyer: 'Write the words for a one-page flyer for a small business.',
        plan: 'Turn the notes from a small business owner into a short, plain business plan. Write 2 to 5 sentences for each part. ' +
            'Where a part has no notes, leave it out, except the summary, which you always write from the other parts.'
    };

    function buildRequest(boxes) {
        const notes = [...document.querySelectorAll('[data-ai-input]')].filter(box => box.value.trim())
            .map(box => box.dataset.aiInput + ':\n' + box.value.trim())
            .concat(boxes.filter(box => box.value.trim()).map(box => '[' + box.id + ']\n' + box.value.trim()));
        return jobs[kind] + ' Use plain, friendly English. Use only the facts in the notes: do not invent prices, numbers, dates, ' +
            'guarantees, licenses, awards or reviews, and do not leave blanks to fill in. Read short notes the way this trade would, ' +
            'and keep the owner\'s own words where the meaning is unclear. No Markdown, no introduction and no closing remarks.\n\n' +
            'Answer with these parts only. Start each one with its name in square brackets on its own line, exactly as shown:\n' +
            boxes.map(box => '[' + box.id + '] ' + box.dataset.ai).join('\n') + (about ? '\n\nThe business, for background only: ' + about : '') + '\n\nNotes:\n' + notes.join('\n\n');
    }

    function readReply(reply, boxes) {
        const parts = {};
        let current = null;
        for (const line of reply.split(/\r?\n/)) {
            const name = line.match(/^[\s*#]*\[(\w+)\][\s*:]*(.*)$/);
            if (name && boxes.some(box => box.id === name[1])) parts[current = name[1]] = name[2];
            else if (current) parts[current] += '\n' + line;
        }
        for (const id in parts) parts[id] = parts[id].replace(/\*\*|__/g, '').replace(/^#+\s*/gm, '').trim();
        // One box needs no name, so accept an answer without it
        if (!Object.keys(parts).length && boxes.length === 1) parts[boxes[0].id] = reply.trim();
        return parts;
    }

    async function ask(message) {
        const connection = new signalR.HubConnectionBuilder().withUrl(hubUrl, { withCredentials: false }).build();
        let reply = '', problem = '';
        const variant = 'ShareSmallBizDocuments';
        connection.on('ReceiveMessage', (user, content, conversation, id) => {
            if (user === variant) reply += content;
            else if (!(id || '').startsWith('conn-')) problem = new DOMParser().parseFromString(content, 'text/html').body.textContent.trim();
        });
        try {
            await connection.start();
            await connection.invoke('SendMessage', 'ShareSmallBiz member', message, 'document-' + Date.now(), variant);
        } finally {
            connection.stop();
        }
        if (problem || !reply.trim()) throw new Error(problem || 'empty');
        return reply;
    }

    function setUpAi() {
        const boxes = [...document.querySelectorAll('[data-ai]')], button = $('aiButton'), status = $('aiStatus');
        let before = null;
        button.addEventListener('click', async () => {
            const inputs = [...boxes, ...document.querySelectorAll('[data-ai-input]')];
            if (!inputs.some(box => box.value.trim())) {
                status.textContent = 'Write a few notes in the boxes above first.';
                inputs.find(box => box.tagName === 'TEXTAREA').focus();
                return;
            }
            const message = buildRequest(boxes);
            if (message.length > 8000) {
                status.textContent = 'That is too much text for one request. Shorten some of the boxes.';
                return;
            }
            const saved = boxes.map(box => box.value);
            button.disabled = true;
            inputs.forEach(box => { box.readOnly = true; });
            status.textContent = 'Writing. This can take up to a minute.';
            try {
                const parts = readReply(await ask(message), boxes);
                if (!Object.keys(parts).length) throw new Error('unreadable');
                boxes.forEach(box => { if (parts[box.id]) box.value = parts[box.id].slice(0, box.maxLength); });
                before = saved;
                $('aiUndo').classList.remove('d-none');
                status.textContent = 'Done. Check every word before you use it, and change anything you like.';
                changed = true;
                update();
            } catch (error) {
                console.error(error);
                status.textContent = /limit|busy/.test(error.message) ? error.message
                    : 'The AI service did not answer. Your text is unchanged. Try again, or write it yourself.';
            } finally {
                button.disabled = false;
                inputs.forEach(box => { box.readOnly = false; });
            }
        });
        $('aiUndo').addEventListener('click', () => {
            boxes.forEach((box, i) => { box.value = before[i]; });
            $('aiUndo').classList.add('d-none');
            status.textContent = 'Your own words are back.';
            update();
        });
        if (!hubUrl || typeof signalR === 'undefined') button.parentElement.classList.add('d-none');
    }

    // -- Start
    const localDate = days => {
        const date = new Date();
        date.setDate(date.getDate() + days);
        return [date.getFullYear(), String(date.getMonth() + 1).padStart(2, '0'), String(date.getDate()).padStart(2, '0')].join('-');
    };
    if (kind === 'quote') {
        $('date').value = localDate(0);
        $('until').value = localDate(30);
        $('number').value = localDate(0).replace(/-/g, '') + '-1';
        addLine();
        $('addLine').addEventListener('click', () => { addLine().querySelector('input').focus(); update(); });
    }
    if (kind === 'flyer') {
        $('picture').addEventListener('change', event => {
            const file = event.target.files[0], picture = $('flyerPicture');
            URL.revokeObjectURL(picture.src);
            picture.classList.toggle('d-none', !file);
            if (file) picture.src = URL.createObjectURL(file); else picture.removeAttribute('src');
        });
        $('flyerPicture').addEventListener('error', event => event.target.classList.add('d-none'));
    }
    if (kind === 'plan')
        $('planDate').textContent = new Date().toLocaleDateString('en-US', { year: 'numeric', month: 'long' });

    const form = document.querySelector('form.no-print');
    form.addEventListener('submit', event => event.preventDefault());
    form.addEventListener('input', () => { changed = true; update(); });
    setUpAi();
    update();

    // Browsers suggest the page title as the PDF's file name
    const title = document.title;
    window.addEventListener('beforeprint', () => {
        const parts = { quote: ['kind', 'number', 'customer'], flyer: ['name', 'headline'], plan: ['name'] }[kind].map(id => $(id).value.trim());
        if (kind === 'plan') parts.push('Business plan');
        document.title = parts.filter(Boolean).join(' - ');
    });
    window.addEventListener('afterprint', () => { document.title = title; });
    $('printButton').addEventListener('click', () => { changed = false; window.print(); });
    window.addEventListener('beforeunload', event => { if (changed) event.preventDefault(); });
})();
