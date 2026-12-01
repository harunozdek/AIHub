# Spec 0019 — RabbitMQ yerel altyapısı ve backend bağlantı ayarları

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0019-plan.md`
- Source: İstek "docker da bir tane rabbitmq ayaga kaldır ve bunun configurationlarını backend projesine
  yaz" (harun.ozdek, 2026-11-30). Clarify kararları C-1…C-7 aşağıda; hepsi önerildiği gibi kabul edildi.
- Design: yok — kullanıcı arayüzü yok.
- Spec onayı: harun.ozdek, 2026-11-30 (self-critique E-1…E-4 önerildiği gibi işlendi).

## Intent
Geliştiriciler yerel ortamda bir RabbitMQ mesaj aracısını tek komutla Docker üzerinde ayağa kaldırmak ve
backend'in bu aracıya bağlanma ayarlarını hazır bulmak istiyor. Başarı: depoyu çeken bir geliştirici tek
komutla RabbitMQ'yu başlatır, backend bağlantı bilgisini yapılandırmadan okur ve bağlantı nesnesini
hazır bulur; hiçbir sır depoya girmez. Bilerek yapılmayan: RabbitMQ'yu kullanan bir iş akışı (mesaj
yayınlama/tüketme) yok; log ingestion Redis Stream'de kalır; PostgreSQL ve Redis için Docker tanımı bu
işin konusu değildir.

### Clarify kararları
- **C-1 Amaç:** Yalnızca altyapı + yapılandırma. Redis Stream'in yerine geçmek ya da RabbitMQ'yu bir
  kullanım senaryosunda kullanmak ayrı bir ADR ve ayrı bir spec ister.
- **C-2 Backend kapsamı:** Ayarların okunması ve doğrulanması + istemci kütüphanesinin bağlantı kaydı.
  Henüz hiçbir bileşen bağlantıyı kullanmaz. `/health` denetimine RabbitMQ eklenmez.
- **C-3 Docker kapsamı:** Yalnızca RabbitMQ.
- **C-4 Erişilemezlik:** Henüz hiçbir özellik RabbitMQ'ya bağlı olmadığından aracıya ulaşılamaması
  backend'in açılışını engellemez; bağlantı ilk kullanımda kurulur.
- **C-5 Sırlar:** Docker tarafında kullanıcı/şifre depoya girmeyen `.env`'den okunur, depoya yalnızca
  `.env.example` girer. Backend tarafında şifre depodaki hiçbir ayar dosyasına yazılmaz (geliştirmede
  `dotnet user-secrets`, üretimde ortam değişkeni — `docs/security.md`).
- **C-6 Yönetim arayüzü:** Açılır; yalnızca yerel makineden erişilebilir.
- **C-7 Test:** Ayar okuma ve doğrulama davranışı konteynersiz testle kanıtlanır. *Revize (plan 0019
  risk 4, R-08; harun.ozdek, 2026-11-30):* gerçek bağlantı (AC-10) tam profilde, test fixture'ının açıp
  kapattığı bir RabbitMQ konteynerine karşı testle kanıtlanır; ilk metin "scripts/check gerçek bir
  RabbitMQ konteyneri çalıştırmaz" idi.

## Requirements
- **R-1 Tek komutla aracı:** Depo kökünden tek bir komut, yönetim arayüzü olan bir RabbitMQ aracısını
  başlatır; tek bir komut da durdurur. Aracının mesaj portu ve yönetim arayüzü yalnızca yerel makineden
  (loopback) erişilebilir.
- **R-2 Kalıcılık:** Aracının verisi (kuyruklar, kalıcı mesajlar) konteyner yeniden başlatıldığında
  korunur; yalnızca açıkça veri silinerek durdurulduğunda kaybolur.
- **R-3 Sırlar depoda değil:** Aracının kullanıcı adı ve şifresi depoda izlenen hiçbir dosyada yer
  almaz. Depo, doldurulacak değişkenleri sır olmayan yer tutucularla gösteren bir örnek dosya taşır;
  gerçek değerlerin yazıldığı dosya git tarafından yok sayılır.
- **R-4 Eksik sır:** Kullanıcı adı ya da şifre tanımlanmadan aracı başlatılmaya çalışılırsa başlatma
  hangi değerin eksik olduğunu söyleyen bir hatayla durur; varsayılan bir şifreyle (ör. `guest`) açılmaz.
- **R-5 Backend ayarları:** Backend RabbitMQ bağlantı ayarlarını (açık/kapalı anahtarı, sunucu, port,
  sanal host, kullanıcı adı, şifre) kendi yapılandırmasından okur. Sır olmayan alanların yerel geliştirme
  değerleri depodaki geliştirme ayarındadır ve orada RabbitMQ **kapalıdır** (E-1). Geliştirici
  RabbitMQ'yu kullanacağı zaman açık/kapalı anahtarını, kullanıcı adı ve şifreyle birlikte sır
  deposundan / ortam değişkeninden açar.
- **R-6 Ayar yoksa ya da kapalıysa:** RabbitMQ ayar bölümü hiç yoksa ya da RabbitMQ kapalıysa backend
  açılır, alanlar doğrulanmaz, bağlantı kaydedilmez ve mevcut her işlev (ingestion, panel, sağlık
  denetimi) değişmeden çalışır.
- **R-7 Ayar geçersizse:** RabbitMQ açıkken bir alan geçersizse (boş sunucu, 1–65535 dışında port, boş
  kullanıcı adı ya da şifre) backend açılışta hangi alanın geçersiz olduğunu söyleyen bir hatayla durur.
  Hata mesajı şifrenin değerini içermez. Ayrım (E-3): geçersiz ayar geliştirici hatasıdır ve gizlenmez;
  aracıya ulaşılamaması çalışma anı durumudur ve açılışı engellemez (R-8).
- **R-8 Aracı kapalıyken:** Ayarlar geçerli ama aracı çalışmıyorken backend açılır, mevcut işlevler
  çalışır ve `/health` RabbitMQ yüzünden sağlıksız dönmez.
- **R-9 Bağlantı hazır:** Ayarlar geçerli ve aracı çalışırken, backend'in kaydettiği bağlantı
  yapılandırmasıyla aracıya bağlantı kurulabilir.
- **R-10 Sır sızmaz:** Şifre hiçbir log satırında, hata yanıtında ya da açılış mesajında görünmez.
- **R-11 Belgelenmiş:** Geliştirici belgesi; aracıyı başlatma/durdurma, `.env` doldurma, backend'de
  RabbitMQ'yu açma ve sırlarını tanımlama, yönetim arayüzüne erişme ve bağlantıyı doğrulama (tek
  komutluk, tekrarlanabilir adım — E-4) adımlarını anlatır.
- **R-12 Portlar değiştirilebilir (E-2):** Aracının mesaj ve yönetim portları yerel örnek dosyadaki
  değişkenlerle değiştirilebilir; verilmezse 5672 ve 15672'dir. Belge, backend'deki port değerinin buna
  uyması gerektiğini söyler.

## User experience
none — no user interface. (Yönetim arayüzü RabbitMQ'nun kendi hazır arayüzüdür; AIHub paneline bir şey
eklenmez.)

## Constraints & out of scope
- Kullanılan imaj resmi RabbitMQ imajının yönetim arayüzlü sürümüdür ve sabit bir sürüm etiketine
  bağlanır (`latest` değil).
- Ortam: yerel geliştirme. Üretim dağıtımı, kümeleme, TLS ve kullanıcı/izin yönetimi kapsam dışıdır.
- **Out of scope:** mesaj yayınlama veya tüketme; Redis Stream'in değiştirilmesi; `/health`'e RabbitMQ
  denetimi; panelde RabbitMQ görünümü; PostgreSQL/Redis için Docker tanımı; e2e altyapısına
  (testcontainers) RabbitMQ eklenmesi.
- Mimari etki: Infrastructure yeni bir dış sistem istemcisi alır. `docs/architecture.md` ve
  `docs/conventions.md` (teknoloji yığını) güncellenir; kullanım senaryosu gelmeden yeni bir ADR
  açılmaz (C-1).
- Split: gerekmez — tek yetenek (yerel aracı + bağlantı ayarı); 10 kriter sınırda, bilerek tek tutuldu.

## Acceptance criteria
- [x] AC-1 — `.env` doldurulmuşken depo kökündeki tek komut aracıyı başlatır; yönetim arayüzü yerel
  makineden `.env`'deki kullanıcıyla girişe izin verir; mesaj portu ve arayüz portu yalnızca
  `127.0.0.1`'e bağlıdır; port değişkenleri verilmezse 5672/15672, verilirse verilen portlar
  kullanılır. (R-1, R-11, R-12)
- [x] AC-2 — Aracı oluşturulmuş bir kuyrukla durdurulup (veri silinmeden) yeniden başlatıldığında
  kuyruk hâlâ vardır; veri silinerek durdurulunca yoktur. (R-2)
- [x] AC-3 — Depoda izlenen hiçbir dosya gerçek kullanıcı adı/şifre içermez; örnek dosya yalnızca yer
  tutucu taşır; `.env` git tarafından yok sayılır. (R-3, R-5)
- [x] AC-4 — Kullanıcı adı ya da şifre tanımsızken başlatma komutu eksik değişkenin adını söyleyerek
  başarısız olur ve aracı ayağa kalkmaz. (R-4)
- [x] AC-5 — Geçerli ayarlarla backend'in okuduğu RabbitMQ ayarları yapılandırmadaki değerlerle aynıdır
  (sunucu, port, sanal host, kullanıcı adı, şifre). (R-5)
- [x] AC-6 — RabbitMQ ayar bölümü yokken ve depodaki geliştirme ayarıyla (RabbitMQ kapalı) backend
  açılır, `/health` sağlıklı döner ve mevcut testlerin tamamı geçer. (R-6)
- [x] AC-7 — RabbitMQ kapalıyken alanlar geçersiz olsa da (boş sunucu, port 0, boş şifre) backend
  açılır. (R-6, E-1)
- [x] AC-8 — RabbitMQ açıkken her geçersiz alan için (boş sunucu; port 0 ve 65536; boş kullanıcı adı; boş şifre)
  açılış, alanın adını içeren bir hatayla durur; mesaj şifre değerini içermez. (R-7, R-10)
- [x] AC-9 — Geçerli ayarlar varken (RabbitMQ açık) ve aracı çalışmıyorken backend açılır, `/health` sağlıklı döner;
  açılış loglarında şifre değeri geçmez. (R-8, R-10)
- [x] AC-10 — Aracı çalışırken backend'in kaydettiği bağlantı yapılandırmasıyla bir bağlantı açılabilir
  (tam profilde, gerçek bir aracıya karşı test — C-7 revize). Belge, aracıyı elle doğrulamak için tek
  komutluk bir adım da içerir (E-4). (R-9, R-11)

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (C-7 / AC-10 revize, R-08) |
| Fix rounds | 3 |
| Review findings: real / noise | 8 / 3 (R1: F-1…F-5 gerçek; R2: N-1, N-2 gerçek, N-3 gürültü; R3: O-2 gerçek, O-1, O-3 gürültü; R4: yok) |
| Regressions introduced | 1 (N-1: F-5 düzeltmesi README'de portu sabitledi; review'da yakalandı, fix-2) |
| Bugs escaped to production | 0 |

## Triage — gürültü gerekçeleri (harun.ozdek, 2026-12-01)
- **N-3** (şifrede `'` varsa tek tırnak önerisi çalışmaz): README notu özel karakterleri zaten sayıyor;
  yalnızca yerel geliştirme belgesi, reviewer da işlem gerektirmediğini belirtti.
- **O-1** (README'de 5672/15672 madde içinde yazılı): hemen sonraki madde portların `.env`'den
  değiştirildiğini söylüyor; değerler varsayılanlardır.
- **O-3** (README satır uzunluğu): Markdown çıktısı aynı; kozmetik.
- 0019 dışı: e2e `izlenen-uygulamalar.spec.ts:172` (0012 CB-6) bir full koşuda bir kez düştü; HEAD'deki
  full koşu 115/115 yeşil; ayrı R-03 işi olarak 0012 altında izlenir. Ayrıca adı yakalanamayan tek
  seferlik bir integration düşüşü görüldü (sonraki dört koşu 214/214); test adı yakalanınca ayrıca izlenir.
