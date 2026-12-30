const test = require('node:test');
const assert = require('node:assert');
const { replaceCoverCredit, creditForMedia } = require('../src/assets/js/cover-credit.js');

const blake = { name: 'Blake Carpenter', profile: 'https://unsplash.com/@blakepnw' };
const rohan = { name: 'Rohan Makhecha', profile: 'https://unsplash.com/@rohanmakhecha' };
const credits = html => [...html.matchAll(/Photo by/g)].length;

test('a new cover replaces the old credit', () => {
    const html = replaceCoverCredit(replaceCoverCredit('<p>Hello</p>', blake), rohan);
    assert.equal(credits(html), 1);
    assert.match(html, /^<p>Hello<\/p>.*Rohan Makhecha/);
});

test('duplicates already saved in a post are cleaned up', () => {
    const saved = c => `<p style="font-size: 12px; text-align: right;"><br>                       <em>Photo by <a href="${c.profile}" target="_blank">${c.name}</a> on <a href="https://unsplash.com" target="_blank">Unsplash</a></em><br>                   </p>`;
    const html = replaceCoverCredit(`<p>Hello</p>${saved(blake)}${saved(rohan)}`, blake);
    assert.equal(credits(html), 1);
    assert.match(html, /Blake Carpenter/);
});

test('a cover that needs no credit removes the old one', () =>
    assert.equal(replaceCoverCredit(replaceCoverCredit('<p>Hello</p>', blake), null), '<p>Hello</p>'));

test('other text is left alone', () => {
    const html = '<p>Photo by Sam on Unsplash</p><p style="text-align: right;">Photo by Sam on Unsplash is my favourite</p>';
    assert.equal(replaceCoverCredit(html, null), html);
});

test('a photographer name cannot add HTML', () =>
    assert.doesNotMatch(replaceCoverCredit('', { name: '<img src=x>', profile: 'javascript:alert(1)' }), /<img|javascript:/));

test('an Unsplash photo in the library keeps its credit', () => {
    assert.deepEqual(creditForMedia({ attribution: 'Photo by Blake Carpenter on Unsplash', storageMetadata: '{"username":"blakepnw"}' }), blake);
    assert.equal(creditForMedia({ attribution: 'Our shop' }), null);
});
