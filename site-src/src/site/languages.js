// The site's languages: each one's tag (its folder, as the app's translations name it), its pages' lang and hreflang,
// its Open Graph locale, its name in itself, and where its typography asks one, the colon after a label (French's after
// a no-break space). English is the pages' own, the rest translations of it.
export const ORIGIN = "https://passenger-ide.net";

export const ENGLISH = { tag: "en", lang: "en", hreflang: "en", locale: "en_US", name: "English" };

export const TRANSLATIONS = [
    { tag: "de", lang: "de", hreflang: "de", locale: "de_DE", name: "Deutsch" },
    { tag: "fr", lang: "fr", hreflang: "fr", locale: "fr_FR", name: "Français", colon: "\u00a0: " },
    { tag: "es", lang: "es", hreflang: "es", locale: "es_ES", name: "Español" },
    { tag: "it", lang: "it", hreflang: "it", locale: "it_IT", name: "Italiano" },
    { tag: "pt", lang: "pt-BR", hreflang: "pt", locale: "pt_BR", name: "Português" },
    { tag: "tr", lang: "tr", hreflang: "tr", locale: "tr_TR", name: "Türkçe" },
    { tag: "zh-Hans", lang: "zh-Hans", hreflang: "zh-Hans", locale: "zh_CN", name: "简体中文" },
    { tag: "ja", lang: "ja", hreflang: "ja", locale: "ja_JP", name: "日本語" },
    { tag: "hi", lang: "hi", hreflang: "hi", locale: "hi_IN", name: "हिन्दी" },
    { tag: "pa", lang: "pa", hreflang: "pa", locale: "pa_IN", name: "ਪੰਜਾਬੀ" },
];

export const LANGUAGES = [ENGLISH, ...TRANSLATIONS];

export function languageOf(tag) {
    const found = LANGUAGES.find(language => language.tag === (tag ?? "en"));
    if (!found) {
        throw new Error(`the site has no language ${tag}`);
    }
    return found;
}

// The colon after a label, as the language writes it.
export function colonOf(language) {
    return language.colon ?? ": ";
}

// A page's address: the home page its folder's.
export function address(page, language = ENGLISH) {
    const prefix = language === ENGLISH ? "" : `/${language.tag}`;
    return page === "index" ? `${prefix}/` : `${prefix}/${page}`;
}
