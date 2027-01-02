# Decisions for every translation

Choices made once, which each language's glossary already follows. A change to one is made here and in every glossary
it reaches, in the same change.

1. **Portuguese (`pt`) is Brazilian Portuguese**: *arquivo*, *tela*, *usuário*, *você*, and Visual Studio's Brazilian
   Portuguese words and Title Case. CLDR's `pt` is Brazilian, Brazil has by far the most of the language's developers,
   and pt-PT reaches `pt` until a `pt-PT` translation is carried, which pt-PT would then reach first. Settings names it
   *Português*, as Brazilians name their language (a `pt-PT` translation would be *Português (Portugal)*), and the macOS
   bundle declares it as `pt`, which AppKit reads as Brazilian Portuguese.
2. **Chinese is Simplified (`zh-Hans`)**, with mainland conventions: zh-CN and zh-SG reach it; Traditional Chinese
   (zh-TW, zh-HK) never does, and would be a `zh-Hant` of its own.
3. **Spanish is neutral**, for every Spanish-speaking country: Microsoft's technical terms and everyday words every
   region reads (*archivo*, *equipo*, *agregar*); never Spain's *fichero* or *ordenador*, nor a region's slang, and no
   *vosotros* forms.
4. **How the reader is addressed:** German *du*, written lowercase (*du*, *dein*, *dir*), as German developers write to
   one another, French *vous*, Spanish *usted*, Italian *tu* (*tu*, *tuo*, *ti*), as Italian developers write to one
   another and Microsoft's Italian asks (*Vuoi salvare le modifiche?*), never *Lei* nor an impersonal *si* standing in
   for the reader, Portuguese *você*, Chinese 你, Hindi आप, Punjabi ਤੁਸੀਂ, Russian *вы* (lowercase), Turkish *siz* (a sentence's plural imperative, *seçin*,
   and its questions, *istiyor musunuz?*, a title's bare imperative, *Kaydet*, as Microsoft's Turkish), and Japanese
   none (never あなた), its sentences polite (です/ます) as Microsoft's Japanese is.
5. **DB Deck**, Passenger's database tool window, is "DB" as the language's usual short form for database and "Deck" as
   a ship's deck: DB-Deck (de), Pont BDD (fr, as *BD* reads as comics), Cubierta BD (es), Ponte DB (it), Convés BD (pt),
   DB डेक (hi), DB ਡੈੱਕ (pa), DB デッキ (ja), DB Güvertesi (tr, DB as Turkish developers write it). Chinese and Russian
   take another picture. Chinese's is 数据库工作台 (zh-Hans), a workbench: its 甲板 is a ship's or a tank's deck and nothing
   more, so 数据库甲板 reads as a ship rather than a window, where a bench that lists schemas, tables and rows and runs
   queries beside them is what the window is. Russian's and Ukrainian's are Панель БД (ru, uk), a panel, as палуба too is a ship's deck
   alone. The same words wherever DB Deck is named.
6. **Step back debugging**, what Record Calls and Step Back make, is never called historical debugging in any
   language: never *verlaufsbezogenes Debuggen* or *Verlaufsdebugging* (de), *débogage historique* (fr), *depuración
   histórica* (es), *debug cronologico* (it), *depuração histórica* (pt), 历史调试 (zh-Hans), 履歴デバッグ (ja, Visual
   Studio's name for IntelliTrace's): it is ステップ バック デバッグ; *geçmiş hata ayıklama* or *geçmişe dönük hata
   ayıklama* (tr): it is *geri adımlı hata ayıklama*. Russian uses *отладка с шагом назад*, never *историческая отладка*.
   Its words are in each glossary. In French it is *débogage à rebours*, and Step Back and Step Forward are *Reculer d’un pas* and *Avancer
   d’un pas*, verbs as the other actions: in *pas en arrière* a reader takes *pas* for a negation first.
7. **Hindi and Punjabi developer terms** are the English word written in Devanagari or Gurmukhi as the language's
   developers say it (*फ़ाइल*, *डीबग*, *कमिट*, *ब्रेकपॉइंट*), with Microsoft's words for everyday commands (*सहेजें*,
   *त्रुटि*) and product names, code and acronyms in Latin letters: never Latin letters for every technical word, and
   never a Sanskrit coinage a developer would not recognize (*समाधान* for solution, *विराम बिंदु* for breakpoint).
8. **Hot Reload** takes Microsoft's own name in each language: kept as Hot Reload in German, Hindi and Punjabi;
   *rechargement à chaud*, *Recarga activa*, *Ricaricamento rapido*, *Recarga Dinâmica*, 热重载, ホット リロード,
   *горячая перезагрузка* and *Çalışırken Yeniden Yükleme* in the others.
9. **Where Visual Studio's word and developers' word differ**, Visual Studio's, except Git's commands and terms where it
   translates them at length or against all use, which keep the word that language's developers use: Spanish *hacer
   rebase*, *stash*, *cherry-pick*; French *dépôt* for repository, and *push*, *pull* and *fetch* as Visual Studio's French Git window shows them; Italian and Portuguese Git words after Visual Studio's
   verb (*Esegui il push*, *Efetuar Push*); Japanese Visual Studio's katakana (プッシュ, フェッチ, リベース, スタッシュ),
   which its developers say too; Turkish Visual Studio's short verbs (*Gönder*, *Çek*, *Getir*, *Hazırla*) and its
   developers' *commit*, *rebase*, *stash* and *cherry-pick*, as Visual Studio's *İşle* reads as "process" and *Sakla* as
   "hide". Russian uses verbs for Git actions such as *Закоммитить…*, *Запушить…* and *Получить изменения (Fetch)*.
   It keeps *Rebase* and uses *отправить* for push in messages and explanations.
   Each glossary's Git rows decide.
10. **French, Italian and Turkish apostrophes** are typographic, ’ (U+2019) in *l’application*, *dell’app*, and before
    a Turkish ending (*Passenger’ın*, *Git’e*), as their typography writes them; it also never quotes a message's braces,
    where a straight `'` before `{` must be doubled. A Turkish ending never joins an argument (`{name}’i`), whose last
    sound Passenger cannot see: a noun after it takes the ending (*{name} dosyası*).
11. **Passenger** is never translated, nor declined where the language can avoid it (German *von Passenger* rather than
    an inflected form).
12. **Languages' names** in Settings are the Unicode CLDR's, each in itself and in the language read now, its first
    letter a capital where CLDR's list style gives one (*Français — Französisch*); Japanese is *日本語*, Turkish
    *Türkçe*.
13. A word one column past the 140% bound may stay where the shorter one would read less naturally and the place has
    room: Punjabi's Undo is ਅਣਕੀਤਾ ਕਰੋ, as it shows in the Edit menu and tips.
14. **A coding agent**, an AI agent connected over MCP, is each language's own word for one (its glossary's agent row),
    Chinese's 智能体 (zh-Hans), never 代理: in Chinese software 代理 is first a proxy (代理服务器, 代理设置), and
    Passenger's own Chinese gives it to an SSH agent (SSH 代理) and a message broker (消息代理), which keep it, so 代理设置
    sent a reader to a network proxy rather than to the agent's own settings. AI 智能体 where the word stands alone (a
    heading, Settings' page) or prose says what connects; a bare 智能体 elsewhere (智能体 Shell, 智能体：{work}).
