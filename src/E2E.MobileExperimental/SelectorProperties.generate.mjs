// Writes SelectorProperties.Data.cs: the scripts and binary properties that the `\p{…}` of a JavaScript `u`
// pattern names, which .NET has no data for. Run it from this directory with the Node that
// SelectorFolds.Data.cs names, so both hold one Unicode version: `node SelectorProperties.generate.mjs`.
//
// The general categories are not here: .NET has them. The names are ECMAScript's, each line a property and its
// aliases. A script this Node's Unicode does not know is left out.
import { writeFileSync } from 'node:fs';

// ECMAScript's binary properties. `Any`, `ASCII` and `Assigned` need no data.
const binary = [
  'ASCII_Hex_Digit AHex',
  'Alphabetic Alpha',
  'Bidi_Control Bidi_C',
  'Bidi_Mirrored Bidi_M',
  'Case_Ignorable CI',
  'Cased',
  'Changes_When_Casefolded CWCF',
  'Changes_When_Casemapped CWCM',
  'Changes_When_Lowercased CWL',
  'Changes_When_NFKC_Casefolded CWKCF',
  'Changes_When_Titlecased CWT',
  'Changes_When_Uppercased CWU',
  'Dash',
  'Default_Ignorable_Code_Point DI',
  'Deprecated Dep',
  'Diacritic Dia',
  'Emoji',
  'Emoji_Component EComp',
  'Emoji_Modifier EMod',
  'Emoji_Modifier_Base EBase',
  'Emoji_Presentation EPres',
  'Extended_Pictographic ExtPict',
  'Extender Ext',
  'Grapheme_Base Gr_Base',
  'Grapheme_Extend Gr_Ext',
  'Hex_Digit Hex',
  'IDS_Binary_Operator IDSB',
  'IDS_Trinary_Operator IDST',
  'ID_Continue IDC',
  'ID_Start IDS',
  'Ideographic Ideo',
  'Join_Control Join_C',
  'Logical_Order_Exception LOE',
  'Lowercase Lower',
  'Math',
  'Noncharacter_Code_Point NChar',
  'Pattern_Syntax Pat_Syn',
  'Pattern_White_Space Pat_WS',
  'Quotation_Mark QMark',
  'Radical',
  'Regional_Indicator RI',
  'Sentence_Terminal STerm',
  'Soft_Dotted SD',
  'Terminal_Punctuation Term',
  'Unified_Ideograph UIdeo',
  'Uppercase Upper',
  'Variation_Selector VS',
  'White_Space space',
  'XID_Continue XIDC',
  'XID_Start XIDS',
];

// The values of `Script` and `Script_Extensions`.
const scripts = [
  'Adlam Adlm',
  'Caucasian_Albanian Aghb',
  'Ahom Ahom',
  'Arabic Arab',
  'Imperial_Aramaic Armi',
  'Armenian Armn',
  'Avestan Avst',
  'Balinese Bali',
  'Bamum Bamu',
  'Bassa_Vah Bass',
  'Batak Batk',
  'Bengali Beng',
  'Beria_Erfe Berf',
  'Bhaiksuki Bhks',
  'Bopomofo Bopo',
  'Brahmi Brah',
  'Braille Brai',
  'Buginese Bugi',
  'Buhid Buhd',
  'Chakma Cakm',
  'Canadian_Aboriginal Cans',
  'Carian Cari',
  'Cham Cham',
  'Cherokee Cher',
  'Chorasmian Chrs',
  'Coptic Copt Qaac',
  'Cypro_Minoan Cpmn',
  'Cypriot Cprt',
  'Cyrillic Cyrl',
  'Devanagari Deva',
  'Dives_Akuru Diak',
  'Dogra Dogr',
  'Deseret Dsrt',
  'Duployan Dupl',
  'Egyptian_Hieroglyphs Egyp',
  'Elbasan Elba',
  'Elymaic Elym',
  'Ethiopic Ethi',
  'Garay Gara',
  'Georgian Geor',
  'Glagolitic Glag',
  'Gunjala_Gondi Gong',
  'Masaram_Gondi Gonm',
  'Gothic Goth',
  'Grantha Gran',
  'Greek Grek',
  'Gujarati Gujr',
  'Gurung_Khema Gukh',
  'Gurmukhi Guru',
  'Hangul Hang',
  'Han Hani',
  'Hanunoo Hano',
  'Hatran Hatr',
  'Hebrew Hebr',
  'Hiragana Hira',
  'Anatolian_Hieroglyphs Hluw',
  'Pahawh_Hmong Hmng',
  'Nyiakeng_Puachue_Hmong Hmnp',
  'Katakana_Or_Hiragana Hrkt',
  'Old_Hungarian Hung',
  'Old_Italic Ital',
  'Javanese Java',
  'Jurchen Jurc',
  'Kayah_Li Kali',
  'Katakana Kana',
  'Kawi Kawi',
  'Kharoshthi Khar',
  'Khmer Khmr',
  'Khojki Khoj',
  'Khitan_Small_Script Kits',
  'Kannada Knda',
  'Kirat_Rai Krai',
  'Kaithi Kthi',
  'Tai_Tham Lana',
  'Lao Laoo',
  'Latin Latn',
  'Lepcha Lepc',
  'Limbu Limb',
  'Linear_A Lina',
  'Linear_B Linb',
  'Lisu Lisu',
  'Lycian Lyci',
  'Lydian Lydi',
  'Mahajani Mahj',
  'Makasar Maka',
  'Mandaic Mand',
  'Manichaean Mani',
  'Marchen Marc',
  'Medefaidrin Medf',
  'Mende_Kikakui Mend',
  'Meroitic_Cursive Merc',
  'Meroitic_Hieroglyphs Mero',
  'Malayalam Mlym',
  'Modi Modi',
  'Mongolian Mong',
  'Mro Mroo',
  'Meetei_Mayek Mtei',
  'Multani Mult',
  'Myanmar Mymr',
  'Nag_Mundari Nagm',
  'Nandinagari Nand',
  'Old_North_Arabian Narb',
  'Nabataean Nbat',
  'Newa Newa',
  'Nko Nkoo',
  'Nushu Nshu',
  'Ogham Ogam',
  'Ol_Chiki Olck',
  'Ol_Onal Onao',
  'Old_Turkic Orkh',
  'Oriya Orya',
  'Osage Osge',
  'Osmanya Osma',
  'Old_Uyghur Ougr',
  'Palmyrene Palm',
  'Pau_Cin_Hau Pauc',
  'Proto_Cuneiform Pcun',
  'Old_Permic Perm',
  'Phags_Pa Phag',
  'Inscriptional_Pahlavi Phli',
  'Psalter_Pahlavi Phlp',
  'Phoenician Phnx',
  'Miao Plrd',
  'Inscriptional_Parthian Prti',
  'Rejang Rjng',
  'Hanifi_Rohingya Rohg',
  'Runic Runr',
  'Samaritan Samr',
  'Old_South_Arabian Sarb',
  'Saurashtra Saur',
  'Seal Seal',
  'SignWriting Sgnw',
  'Shavian Shaw',
  'Sharada Shrd',
  'Siddham Sidd',
  'Sidetic Sidt',
  'Khudawadi Sind',
  'Sinhala Sinh',
  'Sogdian Sogd',
  'Old_Sogdian Sogo',
  'Sora_Sompeng Sora',
  'Soyombo Soyo',
  'Sundanese Sund',
  'Sunuwar Sunu',
  'Syloti_Nagri Sylo',
  'Syriac Syrc',
  'Tagbanwa Tagb',
  'Takri Takr',
  'Tai_Le Tale',
  'New_Tai_Lue Talu',
  'Tamil Taml',
  'Tangut Tang',
  'Tai_Viet Tavt',
  'Tai_Yo Tayo',
  'Telugu Telu',
  'Tifinagh Tfng',
  'Tagalog Tglg',
  'Thaana Thaa',
  'Thai Thai',
  'Tibetan Tibt',
  'Tirhuta Tirh',
  'Tangsa Tnsa',
  'Todhri Todr',
  'Tolong_Siki Tols',
  'Toto Toto',
  'Tulu_Tigalari Tutg',
  'Ugaritic Ugar',
  'Vai Vaii',
  'Vithkuqi Vith',
  'Warang_Citi Wara',
  'Wancho Wcho',
  'Old_Persian Xpeo',
  'Cuneiform Xsux',
  'Yezidi Yezi',
  'Yi Yiii',
  'Zanabazar_Square Zanb',
  'Inherited Zinh Qaai',
  'Common Zyyy',
  'Unknown Zzzz',
];

// Every code point in order, cut before the low surrogates so that no two halves read as a pair.
function codePoints(from, to) {
  const chunks = [];
  for (let at = from; at <= to; at += 0x1000) {
    const length = Math.min(0x1000, to - at + 1);
    chunks.push(String.fromCodePoint(...Array.from({ length }, (_, i) => at + i)));
  }
  return chunks.join('');
}

const halves = [codePoints(0, 0xdbff), codePoints(0xdc00, 0x10ffff)];

function ranges(property) {
  const found = [];
  const pattern = new RegExp(`\\p{${property}}+`, 'gu');
  for (const half of halves) {
    for (const match of half.matchAll(pattern)) {
      const first = match[0].codePointAt(0);
      const last = [...match[0]].at(-1).codePointAt(0);
      if (found.length > 0 && found.at(-1)[1] + 1 === first) found.at(-1)[1] = last;
      else found.push([first, last]);
    }
  }
  return found;
}

const hex = (point) => point.toString(16).toUpperCase();
const encode = (found) =>
  found.map(([low, high]) => (low === high ? hex(low) : `${hex(low)}-${hex(high)}`)).join(' ');

function known(property) {
  try {
    new RegExp(`\\p{${property}}`, 'u');
    return true;
  } catch {
    return false;
  }
}

const entries = [];
for (const names of binary) {
  const all = names.split(' ');
  if (!all.every(known)) throw new Error(`Node does not read ${names}`);
  entries.push([all, ranges(all[0])]);
}
for (const names of scripts) {
  const all = names.split(' ').filter((name) => known(`sc=${name}`));
  if (all.length === 0) {
    console.log(`left out ${names}`);
    continue;
  }
  for (const key of ['sc', 'scx']) {
    const long = key === 'sc' ? 'Script' : 'Script_Extensions';
    const spelled = [...new Set(all)].flatMap((name) => [`${key}=${name}`, `${long}=${name}`]);
    entries.push([spelled, ranges(spelled[0])]);
  }
}

const wrap = (text) => {
  const lines = [];
  for (let at = 0; at < text.length; at += 110) lines.push('        "' + text.slice(at, at + 110) + '"');
  return lines.join(' +\n');
};

writeFileSync(
  new URL('SelectorProperties.Data.cs', import.meta.url),
  `// <auto-generated>
// By SelectorProperties.generate.mjs from Node ${process.versions.node}, Unicode ${process.versions.unicode}. The data is Unicode's (Unicode License v3).
// </auto-generated>

namespace E2E.MobileExperimental;

internal static partial class SelectorChains
{
    /// <summary>Each property as <c>names:ranges</c>, both space-separated, the properties separated by <c>|</c>.</summary>
    private const string PropertyData =
${wrap(entries.map(([names, found]) => `${names.join(' ')}:${encode(found)}`).join('|'))};
}
`,
);
console.log('wrote SelectorProperties.Data.cs');
