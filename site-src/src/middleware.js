// Every page as written: the marks Svelte leaves for a browser to take its components up again taken out (nothing here is
// taken up), a no-break space written as its entity, a translated page's words put in its language, its headings'
// no-break spaces held to what a phone's screen keeps together, and a line break at its end.
import { fitted } from "./site/joining.js";
import { ENGLISH, languageOf } from "./site/languages.js";
import { HAVE } from "./site/pages.js";
import { translated } from "./site/translating.js";

export async function onRequest(context, next) {
    const response = await next();
    if (!response.headers.get("content-type")?.startsWith("text/html")) {
        return response;
    }
    const written = (await response.text()).replace(/<!--(?:\[[!\-0-9]*|\])?-->/g, "").replaceAll("\u00a0", "&nbsp;");
    const language = languageOf(context.currentLocale);
    const page = context.params.page ?? "index";
    const text = fitted(language === ENGLISH ? written : translated(page, language, written, HAVE), page).replace(/\n?$/, "\n");
    return new Response(text, { status: response.status, headers: response.headers });
}
