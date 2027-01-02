# Glossary: Turkish (tr)

Passenger's words in Türkçe: how the language is written, and the word each term takes. Read README.md, beside this file, first.

## Tone and conventions
**The file is `tr`**: .NET's chain takes tr-TR (and tr-CY) to it.

**Address: siz.** Passenger speaks to the reader as Microsoft's Turkish does, politely in the plural *siz*, which the verb
carries and no pronoun needs: an instruction in a sentence is the plural imperative (*Bir dosya seçin*, *Klasörü açın*,
*Yeniden deneyin*), a question asks *siz* (*Değişiklikleri kaydetmek istiyor musunuz?*), a clause conjugates for it
(*siz güvenene kadar* rather than *sen*). Never *sen* or its imperative in a sentence (*seç*, *aç*): that is a title's.
Most of Passenger's words address nobody and need no person at all (*Dosya silindi*, *Proje yükleniyor*).

**Titles** (menus, actions, buttons, tabs, tool windows, dialog titles) are Visual Studio's: the bare imperative of the
verb, last, its object before it in the accusative where it is one thing (*Çözümü Derle*, *Hata Ayıklamayı Başlat*,
*Tümünü Kaydet*, *Dosyayı Aç*), or a noun phrase for a window or a page (*Çözüm Gezgini*, *Çağrı Yığını*). Titles are
in Title Case as Visual Studio's Turkish menus are: every word begins with a capital but *ve*, *ile*, *veya*, *ya da*,
*için* and the question particle *mi*. A sentence (a message, a note, a tip) is in sentence case and ends in its stop.

**The dotted and dotless i.** Turkish has four letters where English has two: *i* and its capital *İ*, *ı* and its
capital *I*. Write each as the word has it, in a title's capitals too: *İptal*, *İçine Adımla*, *İş Parçacıkları*,
*İzin Ver*, *Işık*, never *Iptal* or *Içine*. A word written in capitals (Vim's modes) keeps them: *DEĞİŞTİR*,
*GÖRSEL SATIR*, never *DEĞIŞTIR*. Names and code kept in English keep their own letters (*ID*, *Git*, *Windows*, *Inter*),
never *İD*. A translation is the one place this is decided: Passenger never changes a translated word's case itself,
and where its code would (a title shown in capitals), it does so in the language's own culture.

**Suffixes after a name, code or an argument.** Turkish joins its case and possessive endings to the word before them,
and an ending's vowel follows the word's last vowel (vowel harmony: *-ı -i -u -ü*, *-a -e*, *-da -de*, *-ın -in -un
-ün*) and its consonant the word's last sound (*-da* after a vowel or a voiced sound, *-ta* after *ç f h k p s ş t*).
- **A name, an abbreviation, a number or code** takes its ending after the apostrophe ’ (U+2019), by how the name is
  said: *Passenger’ın*, *Passenger’a*, *Passenger’da* (said *pasincır*), *Git’in*, *Git’e*, *Git’te*, *.NET’in*,
  *.NET’e*, *C#’ın*, *C#’a*, *NuGet’ten*, *Docker’ı*, *Godot’nun*, *Godot’ya* (said *godo*), *MSBuild’e*, *Roslyn’in*,
  *commit’i*, *commit’ler*. Prefer a sentence that leaves Passenger unsuffixed (decision 11): *Passenger … kapattı*
  rather than *Passenger’ın kapattığı*.
- **Never an ending on an `{argument}`.** Passenger cannot see what `{name}` will be, so it cannot know its last vowel
  or sound: `{name}’i`, `{file}’da`, `{count}’u` are always wrong for some value. Write the sentence so the argument
  stands bare, as the other glossaries do for agreement:
  - a noun after it carries the ending, the argument its bare first part (*`{name}` dosyası açılamadı*, *`{project}`
    projesine eklendi*, *`{branch}` dalından*, *`{tool}` aracı*, *`{app}` uygulaması*);
  - or it stands after a colon (*Açılamadı: {name}*) or in quotation marks followed by *adlı*/*adındaki*
    (*“{name}” adlı dosya*);
  - or it is the sentence's subject, in the nominative (*{name} yanıt vermiyor*).
  The same holds for a count's `#`: a noun after it carries the ending (*# dosyada*), never `#’de`.
- **ICU and the apostrophe:** the typographic ’ never quotes a message's braces, as decision 10 says for French and
  Italian; a straight `'` before `{` or `}` would, and is never written. `just xlf check tr` notes a straight one between
  letters and warns on an ending after an argument.

**Quotation marks** around a name are “…” (U+201C, U+201D), CLDR's for Turkish, ‘…’ inside them: `“{name}”`. Number
formatting is the culture's own (a point between thousands, a comma before a fraction, the percent sign first: *%50*),
which the `{n, number}` arguments write; never type a number's separators.

**Plurals:** `one`, `other` (CLDR): `one` is exactly 1, `other` everything else. A noun after a number is singular in
Turkish (*1 dosya*, *3 dosya*, never *3 dosyalar*), so `one` and `other` mostly say the same words, and both are written
where the English has `one`: `{count, plural, one {# dosya} other {# dosya}}`. An English `one` naming the one thing
writes it (`one {dosya} other {# dosya}`), and every exact case the English has is kept (`=0 {Dosya bulunamadı}`). The
plural ending *-lar*/*-ler* stands only where no number does (*Dosyalar kaydedildi*); *birkaç*, *her*, *hiçbir* and *kaç*
take the singular too.

**Ellipsis:** a title that asks more ends in the one character … (U+2026), as in English (*Yeniden Adlandır…*).

**Length:** Turkish runs 10–30% longer than English, in long words rather than many (*yapılandırılamadı*). Titles are
tight: of two right words take the shorter (*Çalıştır* rather than *Çalıştırmayı Başlat*), never an abbreviation
Microsoft's Turkish would not write.

## Using this glossary

- A term here is the translation, wherever the English says it, in every file: the eleven languages each read one way.
  The English column is how Passenger says it; the note says what it is in Passenger where the word alone could mislead.
- **Keep** says `keep` for a word written exactly as in English (Latin letters, its own capitals); its endings follow
  the apostrophe rule above (*commit’i*, *heap’te*).
- Names of products, programs, formats and code are never translated (README.md, "What stays as written"), and are not
  listed here.
- **How each term is weighed:** Visual Studio's Turkish where Visual Studio shows it every day (*çözüm*, *kesme
  noktası*, *Üzerinden Adımla*, *çağrı yığını*, *iş parçacığı*, *özel durum*), Microsoft's Turkish terminology for
  general words (*kaydet*, *geri al*, *ayarlar*, *güncelleştirme*), and otherwise the word Turkish .NET developers write
  (*commit*, *rebase*, *port*, *heap*, *ajan*), each such row's note saying why. Another program's own Turkish wins for
  its own things: Godot's Turkish editor says *sahne*, *düğüm*, *betik*.
- A term that is missing: choose it by the same sources and rules, and add it under "Added while translating" at the end
  of this file, with the file and key where it first appears, in the change that first uses it, so every translation
  after uses it too.
- Plural forms, quotation marks and endings follow the conventions above; a title follows the title style above, a
  sentence the sentence style.

## Terms (302)


### Solutions and projects

| English | Türkçe | Keep | Note |
|---|---|---|---|
| solution | çözüm |  | a .sln or .slnx and the projects it lists; Visual Studio's Turkish, shown every day (Çözüm Gezgini) |
| Solution (the Explorer's view) | Çözüm |  | the view switch naming the view of the solution's projects, beside Dosyalar |
| project | proje |  | a .csproj or other project file |
| solution folder | çözüm klasörü |  | a folder inside a solution |
| open folder | açık klasör |  | the folder the window has open |
| file | dosya |  |  |
| folder | klasör |  |  |
| path | yol |  | a file's place on disk |
| item | öğe |  | a file a project includes (Yeni Öğe, as Visual Studio's Add New Item) |
| reference | başvuru |  | a project's, package's or assembly's; Visual Studio's Turkish, shown every day (Başvuru Ekle) |
| target framework | hedef çerçeve |  | net10.0 and the like |
| template | şablon |  | a project or item template |
| workload | iş yükü |  | a .NET workload (Android, iOS); Visual Studio Installer's Turkish |
| SDK | SDK | keep | the .NET SDK |
| runtime | çalışma zamanı |  | the .NET runtime |

### Build and run

| English | Türkçe | Keep | Note |
|---|---|---|---|
| build | derleme (n.), derle (v.) |  | Visual Studio's Turkish, shown every day (Çözümü Derle, Derleme: 1 başarılı) |
| rebuild | yeniden derle |  | Çözümü Yeniden Derle |
| clean | temizle |  | Çözümü Temizle |
| run | çalıştır; Çalıştır (window) |  | the verb; the Run window |
| run configuration | çalıştırma yapılandırması |  | what Run and Debug start |
| launch profile | başlatma profili |  | launchSettings.json's profiles |
| startup project | başlangıç projesi |  |  |
| build configuration | derleme yapılandırması |  | Debug or Release, and the platform |
| Debug, Release | Debug, Release | keep | the configurations' own names |
| publish | yayımla |  | Visual Studio's Publish (Yayımla) |
| deploy | dağıt |  | to a device or a host (dağıtım, the noun) |
| output | çıkış |  | a build's or a program's; Visual Studio's Output window (Çıkış) |
| console | konsol |  |  |
| terminal | terminal |  | also the Terminal window |
| process | işlem |  | a running program's; Visual Studio's Turkish (İşleme İliştir) |
| program | program |  |  |
| app | uygulama |  |  |
| environment variable | ortam değişkeni |  |  |
| device | cihaz |  | a phone, tablet or this machine |
| emulator | öykünücü |  | Android's; Microsoft's Turkish |
| simulator | simülatör |  | an iOS simulator |

### Debugging

| English | Türkçe | Keep | Note |
|---|---|---|---|
| debug | hata ayıkla (v.); Hata Ayıklama (window) |  | Visual Studio's Turkish, shown every day (Hata Ayıklamayı Başlat) |
| debugger | hata ayıklayıcı |  |  |
| breakpoint | kesme noktası |  | Visual Studio's Turkish, shown every day |
| method breakpoint | yöntem kesme noktası |  |  |
| data breakpoint | veri kesme noktası |  | breaks when a value changes |
| condition | koşul |  | a breakpoint's |
| tracepoint | izleme noktası |  | a breakpoint that logs a message |
| exception | özel durum |  | Visual Studio's Turkish, shown every day (Özel Durum Ayarları); never istisna |
| exception settings | özel durum ayarları |  |  |
| watch | gözcü |  | an expression watched while paused; Visual Studio's Turkish (Gözcü 1, Hızlı Gözcü) |
| evaluate expression | ifadeyi değerlendir |  |  |
| expression | ifade |  |  |
| value | değer |  |  |
| variable | değişken |  |  |
| local variable | yerel değişken |  | also the Locals: Yereller |
| call stack | çağrı yığını |  | the Frames; Visual Studio's Turkish, shown every day |
| frame (stack) | çerçeve |  | a stack frame (yığın çerçevesi) |
| thread | iş parçacığı |  | Visual Studio's Turkish, shown every day (İş Parçacıkları window) |
| step over | Üzerinden Adımla |  | Visual Studio's Turkish, shown every day |
| step into | İçine Adımla |  | Visual Studio's Turkish, shown every day |
| step out | Dışına Adımla |  | Visual Studio's Turkish, shown every day |
| smart step into | Akıllı İçine Adımla |  | chooses which call to step into |
| run to cursor | İmlece Kadar Çalıştır |  | Visual Studio's Turkish |
| set next statement | Sonraki Deyimi Ayarla |  |  |
| Just My Code | Yalnızca Kendi Kodum |  | Visual Studio's Turkish (Hata Ayıklama \| Seçenekler) |
| attach to process | İşleme İliştir |  |  |
| detach | ayır |  | Visual Studio's Tümünü Ayır |
| pause | duraklat |  | Pause Program |
| resume | sürdür |  | Resume Program |
| stop | durdur |  |  |
| restart | yeniden başlat |  |  |
| Hot Reload | Çalışırken Yeniden Yükleme |  | applies code changes to a running app; decision 8: Microsoft's Turkish name |
| Step Back | Geri Adımla |  | goes back to a recorded moment |
| Step Forward | İleri Adımla |  |  |
| Record Calls | Çağrıları Kaydet |  | turns step back debugging's recording on |
| step back debugging | geri adımlı hata ayıklama |  | the feature's name; never geçmiş or geçmişe dönük hata ayıklama (decision 6) |
| decompile | kaynak koda dönüştür |  | decompiled: kaynak koda dönüştürülmüş |
| Compiled Code | Derlenmiş Kod |  | tool window: IL and decompiled C# |
| module | modül |  | a loaded assembly (Modüller) |
| symbol | sembol |  | a code symbol; debug symbols |
| Live Visual Tree | Canlı Görsel Ağaç |  | tool window: a running app's elements; Visual Studio's Turkish |
| Select Element | Öğe Seç |  | picks an element in the running app |
| inspector | denetçi |  | Passenger's part inside a running app |

### Code

| English | Türkçe | Keep | Note |
|---|---|---|---|
| code | kod |  |  |
| refactor | yeniden düzenle; yeniden düzenleme (n.) |  | Visual Studio's Turkish (Hızlı Eylemler ve Yeniden Düzenlemeler) |
| rename | yeniden adlandır |  |  |
| extract method | Yöntemi Ayıkla |  | Visual Studio's Turkish |
| inline | satır içine al |  |  |
| change signature | İmzayı Değiştir |  |  |
| safe delete | Güvenli Sil |  |  |
| move | taşı |  | Move… (a type, a file) |
| pull members up / push members down | Üyeleri Yukarı Çek / Üyeleri Aşağı İt |  |  |
| optimize imports | İçeri Aktarmaları İyileştir |  | removes and sorts the usings |
| code cleanup | kod temizleme |  |  |
| reformat code | Kodu Yeniden Biçimlendir |  |  |
| fixes and refactorings | düzeltmeler ve yeniden düzenlemeler |  | Show Fixes and Refactorings, whose list is titled so (AssistWords, FixesAndRefactorings) |
| light bulb | ampul |  | the gutter's mark of fixes; SettingsWords, MarkFixesLabel |
| completion | kod tamamlama |  | the code completion list |
| parameter info | parametre bilgisi |  |  |
| go to declaration | Bildirime Git |  |  |
| find usages | Kullanımları Bul |  |  |
| usage | kullanım |  |  |
| hierarchy | hiyerarşi |  | Call Hierarchy, Type Hierarchy |
| declaration | bildirim |  |  |
| definition | tanım |  | Visual Studio's Tanıma Git |
| implementation | uygulama |  | Visual Studio's Uygulamaya Git; an app is uygulama too, which its place tells apart |
| namespace | ad alanı |  |  |
| type | tür |  | a code type (class, struct) |
| class | sınıf |  |  |
| interface | arabirim |  | Microsoft's Turkish, shown every day (Arabirimi Ayıkla) |
| struct | yapı |  | Microsoft's Turkish |
| enum | sabit listesi |  | Microsoft's Turkish; the keyword stays enum |
| member | üye |  |  |
| method | yöntem |  | Microsoft's Turkish (Yöntemi Ayıkla); never metot in Passenger's words |
| function | işlev |  |  |
| property | özellik |  |  |
| field | alan |  |  |
| event | olay |  |  |
| parameter | parametre |  |  |
| argument | bağımsız değişken |  | Microsoft's Turkish |
| attribute | öznitelik |  | a C# attribute; an XML attribute too |
| keyword | anahtar sözcük |  |  |
| statement | deyim |  | Visual Studio's Sonraki Deyimi Ayarla |
| generated code | oluşturulan kod |  |  |
| source generator | kaynak oluşturucu |  |  |
| analyzer | çözümleyici |  | Visual Studio's Turkish, shown every day (a project's Çözümleyiciler node) |
| language server | dil sunucusu |  |  |
| error | hata |  |  |
| warning | uyarı |  |  |
| Problems | Sorunlar |  | tool window |
| solution-wide analysis | çözüm genelinde analiz |  |  |
| code clones | kod kopyaları |  | Find Code Clones |
| Dependency Map | Bağımlılık Haritası |  | tool window |

### The editor

| English | Türkçe | Keep | Note |
|---|---|---|---|
| editor | düzenleyici |  |  |
| tab | sekme |  | an editor's tab |
| split | böl; Bölmeyi Kaldır |  | Split Right, Unsplit |
| caret | imleç |  | the text cursor |
| selection | seçim |  |  |
| line | satır |  | a line of text |
| column | sütun |  | a column of text or of a table |
| line break | satır sonu |  |  |
| indent | girinti |  | indentation |
| whitespace | boşluk |  | Show Whitespaces: Boşlukları Göster |
| soft wrap | sözcük kaydırma |  | Visual Studio's Word Wrap |
| collapse, expand | daralt, genişlet |  | folding |
| bookmark | yer işareti |  |  |
| gutter | gösterge kenar boşluğu |  | the editor's margin of marks; Visual Studio's indicator margin |
| encoding | kodlama |  | a file's |
| undo, redo | geri al, yinele |  |  |
| copy, paste, cut | kopyala, yapıştır, kes |  |  |
| save, save all | kaydet, tümünü kaydet |  |  |
| open, close | aç, kapat |  |  |
| reload | yeniden yükle |  |  |
| delete | sil |  | a file, a row: gone |
| remove | kaldır |  | from a list or a project: kept elsewhere |
| add | ekle |  |  |
| new | yeni |  | New File, New Project |
| duplicate | çoğalt |  |  |
| comment | açıklama |  | a code comment; Visual Studio's Seçimi Açıklama Satırı Yap |
| find, replace | bul, değiştir |  |  |
| find in files | Dosyalarda Bul |  |  |
| find action | Eylem Bul |  |  |
| go to | … Git |  | the place in the dative first: Dosyaya Git, Satıra Git, Sembole Git |
| navigate | Gezin |  | the menu |
| preview | önizleme |  | XAML, Markdown, HTML preview |
| designer | tasarımcı |  | View Designer |
| Toolbox | Araç Kutusu |  | tool window; Visual Studio's Turkish |
| control | denetim |  | a UI control; Microsoft's Turkish |
| element | öğe |  | a XAML or UI element |
| binding | bağlama |  | a data binding |
| read-only | salt okunur |  |  |

### The window

| English | Türkçe | Keep | Note |
|---|---|---|---|
| tool window | araç penceresi |  |  |
| Explorer | Gezgin |  | tool window: the folder's and solution's files |
| Structure | Yapı |  | tool window: the file's outline |
| stripe | şerit |  | the bars of tool window buttons down the window's sides |
| layout | düzen |  |  |
| dock, float, pin | yerleştir, serbest bırak, sabitle |  |  |
| toolbar | araç çubuğu |  |  |
| title bar | başlık çubuğu |  |  |
| status bar | durum çubuğu |  |  |
| menu | menü |  |  |
| context menu | bağlam menüsü |  |  |
| dialog | iletişim kutusu |  |  |
| window | pencere |  |  |
| action | eylem |  | an IDE command |
| shortcut | kısayol |  | a key that runs an action |
| keymap | tuş eşlemesi |  |  |
| Welcome | Hoş Geldiniz |  | the start page |
| recent | son kullanılan |  | Recent Files: Son Dosyalar |
| What's New | Yenilikler |  |  |
| update | güncelleştirme (n.), güncelleştir (v.) |  | Passenger's own update; Microsoft's Turkish |
| Restart to Update | Güncelleştirip Yeniden Başlat |  | an action title; Güncelleştirmek İçin Yeniden Başlat ran past the title width |
| download | indir |  |  |
| install, uninstall | yükle, kaldır |  |  |
| sign in | oturum aç |  |  |
| password | parola |  |  |
| browser | tarayıcı |  |  |

### Settings and the look

| English | Türkçe | Keep | Note |
|---|---|---|---|
| Settings | Ayarlar |  | the dialog, and its pages |
| setting, option | ayar, seçenek |  | a row of Settings |
| Apply, Cancel, OK | Uygula, İptal, Tamam |  | a dialog's buttons |
| Appearance | Görünüm |  | Settings page |
| theme | tema |  |  |
| dark, light | koyu, açık |  | a theme's variant |
| color scheme | renk düzeni |  | the code's colors |
| icon theme | simge teması |  |  |
| font, font size | yazı tipi, yazı tipi boyutu |  |  |
| display scale | ekran ölçeği |  |  |
| high contrast | yüksek karşıtlık |  | Microsoft's Turkish |
| language | dil |  | the language a person reads (Ayarlar \| Genel \| Dil) |
| programming language | dil |  | C#, XAML, GDScript |
| system | sistem |  | as in "System follows your system's languages" |

### Trust and agents

| English | Türkçe | Keep | Note |
|---|---|---|---|
| trusted folder | güvenilen klasör |  |  |
| trust | güven |  | Trust Folder: Klasöre Güven |
| untrusted | güvenilmeyen |  |  |
| agent | ajan |  | a coding agent connected over MCP; Turkish developers' word (kodlama ajanı): Microsoft's aracı reads beside araç (tool) as "its tool" |
| MCP server | MCP sunucusu |  |  |
| tool | araç |  | an agent's MCP tool |
| allow, deny | izin ver, reddet |  | an agent's question |
| Local History | Yerel Geçmiş |  |  |
| change set | değişiklik kümesi |  | an entry of Local History |
| label | etiket |  | Put Label |

### Git

| English | Türkçe | Keep | Note |
|---|---|---|---|
| repository | depo |  | Visual Studio's Turkish Git word |
| commit | commit (n.), commit et (v.) | keep | decision 9: Visual Studio's İşle reads as "process", and Turkish developers write commit (commit’i, commit’ler) |
| amend | commit’i düzelt |  | change the last commit |
| push | gönder |  | Visual Studio's Turkish Git word (Gönder) |
| pull | çek |  | Visual Studio's Turkish Git word (Çek) |
| fetch | getir |  | Visual Studio's Turkish Git word (Getir) |
| branch | dal |  | Visual Studio's and Git's own Turkish book's word |
| tag | etiket |  | a Git tag |
| remote | uzak depo |  |  |
| merge | birleştir |  |  |
| rebase | rebase (n.), rebase et (v.) | keep | decision 9: Turkish developers' word; Visual Studio's Yeniden Temel Al runs long |
| cherry-pick | cherry-pick | keep | Turkish developers' word |
| stash, unstash | stash, stash’i uygula | keep | Turkish developers' word; Visual Studio's Sakla reads as "hide" |
| stage, unstage | hazırla, hazırlamayı kaldır |  | Git's index; Visual Studio's Turkish (Hazırlanan Değişiklikler) |
| conflict | çakışma |  |  |
| resolve | çöz |  |  |
| Accept Yours, Accept Theirs | Geçerliyi Kabul Et, Geleni Kabul Et |  | a conflict's sides: the branch checked out, the one coming in |
| working tree | çalışma ağacı |  | the files checked out |
| worktree | worktree | keep | git worktree |
| diff | fark |  | Show Diff: Farkı Göster |
| compare | karşılaştır |  | Compare Files, Compare with Branch |
| revision | revizyon |  |  |
| history | geçmiş |  | Show History, the log |
| roll back | geri al |  | Rollback Lines: put lines back as committed, which undoes their changes |
| revert | geri döndür |  | a commit undone by a new one; Visual Studio's Turkish |
| check out | kullanıma al |  | Visual Studio's Turkish Git word |
| clone | klonla |  | Turkish developers' word: Visual Studio's Kopyala is Copy's |
| annotate | ek açıklama |  | Annotate with Git Blame |
| submodule | alt modül |  |  |
| detached HEAD | ayrılmış HEAD |  |  |
| signing | imzalama |  | Commit Signing |

### Packages and tests

| English | Türkçe | Keep | Note |
|---|---|---|---|
| package | paket |  | a NuGet package |
| feed | akış |  | a NuGet feed |
| version | sürüm |  |  |
| vulnerability | güvenlik açığı |  |  |
| deprecated | kullanım dışı |  |  |
| transitive | geçişli |  | a package another brings in |
| restore | geri yükle |  | NuGet's restore |
| user secrets | kullanıcı gizli dizileri |  | Microsoft's Turkish (Kullanıcı Gizli Dizilerini Yönet) |
| development certificate | geliştirme sertifikası |  | the HTTPS one |
| test | test |  |  |
| Unit Tests | Birim Testleri |  | tool window |
| test session | test oturumu |  |  |
| continuous testing | sürekli test |  |  |
| coverage | kapsam |  | Coverage window |
| passed, failed, skipped | başarılı, başarısız, atlandı |  | a test's outcome |
| step definition | adım tanımı |  | a Reqnroll binding |
| Step Library | Adım Kitaplığı |  | tool window |
| feature file, scenario, step | özellik dosyası, senaryo, adım |  | Gherkin's |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords |

### Containers, services and the web

| English | Türkçe | Keep | Note |
|---|---|---|---|
| container | kapsayıcı |  | Visual Studio's Turkish (Kapsayıcılar window) |
| image | görüntü |  | a container image (kapsayıcı görüntüsü) |
| service | hizmet |  | a Compose or .NET service |
| replica | çoğaltma |  |  |
| resource | kaynak |  | an Aspire resource |
| orchestration | orkestrasyon |  | Add Aspire Orchestration |
| dashboard | pano |  |  |
| logs, traces, metrics | günlükler, izlemeler, ölçümler |  |  |
| structured logs | yapılandırılmış günlükler |  |  |
| telemetry | telemetri |  |  |
| endpoint | uç nokta |  |  |
| request, response | istek, yanıt |  |  |
| port | port | keep | Turkish developers' word; Microsoft's bağlantı noktası runs long in every row it shows |
| volume | birim |  | a container volume |

### Profiling

| English | Türkçe | Keep | Note |
|---|---|---|---|
| Performance Profiler | Performans Profil Oluşturucu |  | tool window; Visual Studio's Turkish |
| profile | profil oluştur |  | the verb: run under the profiler |
| snapshot | anlık görüntü |  |  |
| memory snapshot | bellek anlık görüntüsü |  | Get Memory Snapshot |
| heap | heap | keep | Turkish developers' word: Microsoft's yığın is the call stack's here |
| allocation | ayırma |  |  |
| recording | kayıt |  |  |

### Databases

| English | Türkçe | Keep | Note |
|---|---|---|---|
| database | veritabanı |  |  |
| DB Deck | DB Güvertesi |  | Passenger's database tool window: DB as Turkish developers write it, and a ship's deck (decision 5) |
| connection | bağlantı |  | a database connection |
| connection string | bağlantı dizesi |  |  |
| table, row | tablo, satır |  |  |
| query | sorgu |  |  |
| schema | şema |  |  |
| migration | geçiş |  | an EF Core migration; Microsoft's Turkish (Geçişler) |

### Godot

| English | Türkçe | Keep | Note |
|---|---|---|---|
| game | oyun |  | a Godot game |
| scene, node, script | sahne, düğüm, betik |  | as Godot's Turkish editor names them; a dependency map's node is düğüm too |
| signal | sinyal |  | as Godot's Turkish editor writes it |
| shader | gölgelendirici |  | as Godot's Turkish editor writes it |
| addon | eklenti |  | Passenger's Godot addon |
| export, export template | dışa aktar, dışa aktarma şablonu |  |  |
| game loop | oyun döngüsü |  | Pause Game Loop |
| frame (game) | kare |  | a game's frame (Sonraki Kare) |
| Godot's editor | Godot düzenleyicisi |  | the person's Godot editor |

## Added while translating

| English | Türkçe | Keep | First at (file, key) |
|---|---|---|---|
| Trash | Çöp Kutusu |  | Trash.resx; macOS's and Windows' Turkish (Geri Dönüşüm Kutusu on Windows is the system's own name, said by the system) |
| Refresh | Yenile |  | ActionTitles, Refresh |
| Vim's modes INSERT / VISUAL / VISUAL LINE / VISUAL BLOCK / REPLACE | EKLE / GÖRSEL / GÖRSEL SATIR / GÖRSEL BLOK / DEĞİŞTİR |  | WindowWords, Vim*: capitals with the dotted İ |
| moment (step back debugging) | an |  | DebuggingWords, MomentOf |
| live stop | canlı durma noktası |  | DebuggerWords |
| Folding (menu), outlining | Ana Hat |  | MenuTitles, Folding |
| Toggle (a mark on or off) | … Aç/Kapat |  | ActionTitles, ToggleBreakpoint |
| region (of the window, Next Region); region (#region) | bölge |  | ActionTitles, NextRegion |
| Switcher | Geçiş Listesi |  | ActionTitles, Switcher |
| Search Everywhere; Go to Everything | Her Yerde Ara; Her Şeye Git |  | ActionTitles, GoToEverything |
| occurrence | geçiş yeri |  | ActionTitles, NextOccurrence |
| test double; fake | test çifti; sahte nesne |  | ActionTitles, FillArgumentsWithDoubles |
| Unwrap | Sarmalamayı Kaldır |  | ActionTitles, Unwrap |
| mute breakpoints | Kesme Noktalarını Sessize Al |  | ActionTitles, MuteBreakpoints |
| Callers / Callees; Supertypes / Subtypes | Çağıranlar / Çağrılanlar; Üst Türler / Alt Türler |  | ToolWindowWords, Callers |
| staged / partly staged (a changed file's tag); Unversioned Files | hazırlanmış / kısmen hazırlanmış; Sürümü Denetlenmeyen Dosyalar |  | VcsWords, StagedTag; ToolWindowWords, UnversionedGroup |
| stash pop; Soft / Mixed / Hard (reset), Sign-off | Pop; kept |  | ToolWindowWords, PopStash |
| advisory; severity (Low / Moderate / High / Critical) | danışma belgesi; önem derecesi (Düşük / Orta / Yüksek / Kritik) |  | ToolWindowWords, Advisory |
| package source mapping; credentials | paket kaynağı eşlemesi; kimlik bilgileri |  | ToolWindowWords, SourceMapping |
| health (container, resource) | Sistem Durumu |  | ToolWindowWords, DetailsHealth |
| container engine | kapsayıcı altyapısı |  | ToolWindowWords, EngineWell |
| design-time build; code-behind | tasarım zamanı derlemesi; arka plan kodu |  | WindowWords, WaitingToRename |
| diagnostic port | tanılama portu |  | WindowWords, WaitingForDiagnosticPort |
| Match case / Words / Regex / In selection | Büyük/küçük harf eşleştir / Sözcükler / Regex / Seçimde |  | WindowWords, Option* |
| signposts; cognitive complexity | yol işaretleri; bilişsel karmaşıklık |  | SettingsWords, SignpostsLabel |
| inlay hints; live template; postfix completion | satır içi ipuçları; canlı şablon; sonek tamamlama |  | SettingsWords, ParameterHintsLabel |
| sound cue; screen reader | ses ipucu; ekran okuyucu |  | SettingsWords, SoundCuesLabel |
| chord (keys); mouse shortcut; modifier keys | tuş dizisi; fare kısayolu; değiştirici tuşlar |  | SettingsWords, KeymapChordsItBegins |
| Edit and Continue; symbol server | Düzenle ve Devam Et; sembol sunucusu |  | SettingsWords, HotReloadWhileDebuggingLabel |
| lockfile; registry (container) | kilit dosyası; kayıt defteri |  | SettingsWords, WebRuntimeNote |
| Settings pages: Build, Run and Debug / Languages and Frameworks / Agents | Derle, Çalıştır, Hata Ayıkla / Diller ve Çerçeveler / Ajanlar |  | SettingsWords, *Page: the shorter form, as the Settings tree has room for it |
| hit (n.), hit count; snapshot point | isabet, isabet sayısı; anlık görüntü noktası |  | DebuggingWords, HitCount |
| user code / external code / unhandled | kullanıcı kodu / dış kod / işlenmemiş |  | DebuggingWords, UserCode |
| implicit evaluation; debug adapter | örtük değerlendirme; hata ayıklama bağdaştırıcısı |  | DebuggingWords, AdapterMissing |
| key names (Ctrl, Shift, Enter, Escape, Tab, Space) | kept, as Turkish keyboards print them; mouse gestures translated (Tıklama, Çift Tıklama, Sağ Tıklama) |  | KeyNames |
| Apply Hot Reload Changes | Kod Değişikliklerini Uygula |  | Visual Studio's Turkish title for the same button; the long form ran past the title width |
| Unity Editor | Unity Editor | keep | the product's name, in titles too (Unity Editor’da Hata Ayıkla) |
| Get Snapshot; Kill (the profiler's) | Anlık Görüntü Al; Sonlandır |  | ProfilingWords |
| Submit (a table's changes); production (a connection's mark) | Gönder; üretim |  | DatabaseWords |
| Don't start (a service); Prune | Başlatma; Temizle |  | LaunchWords, ContainerWords |
| Vim mode's own errors | E-numbers kept, words Passenger's own |  | never Vim's own Turkish catalog |
| Applications folder (macOS); Finder | Uygulamalar klasörü; Finder |  | macOS's own Turkish name for the folder; UpdatesWords, Translocated |
| display (X's, which a window opens on); desktop session; X forwarding | ekran; masaüstü oturumu; X yönlendirmesi |  | CommandLineWords, NoDisplaySet |
| class diagram (a .cd file, shown in the Dependency Map) | sınıf diyagramı |  | MapWords, DiagramHeading |
| compartment (a type's box's group of fields, properties, methods or events) | bölme |  | MapWords, KindCompartment |
| interceptor (C#, the method that runs in place of a call) | engelleyici |  | ActionTitles, GoToInterceptor; Microsoft Learn's Turkish (Engelleyiciler) |
