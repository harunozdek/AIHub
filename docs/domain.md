# Domain

> **Bootstrap'te dolduruldu, 2026-10-26'da ADR 0001 ile revize edildi.** İş, insanlar ve ajanlar
> arasındaki ortak dil. Bir terim burada yoksa, AI onun anlamını kendisi uydurur.

## Ubiquitous language

Bu terimler **kodda da aynı (İngilizce) biçimleriyle** geçer, böylece sözlük ile kod birebir
örtüşür — genel kod dili Türkçe olsa bile (`docs/conventions.md`, Language).

| Term | Meaning | Notes / not to be confused with |
|---|---|---|
| LogEntry | AIHub'a ulaşan ve saklanan tek log kaydı | Ham HTTP isteği değil; doğrulanmış ve maskelenmiş kayıt |
| ServiceName | Logu gönderen kaynak servisin kimliği (ör. `odeme-servisi`) | İstemcinin gönderdiği metne güvenilmez: API anahtarına bağlı olan değer esastır |
| LogLevel | Kaydın önem derecesi: `Info`, `Warning`, `Error`, `Critical` | Dört değerden fazlası yok; `Debug`/`Trace` kabul edilmez |
| StackTrace | Exception'ın çağrı yığını metni | Message ile karıştırılmaz: Message insan için, StackTrace makine içindir |
| ExceptionType | Exception'ın tam tip adı (ör. `System.NullReferenceException`) | Java tarafında karşılığı tam sınıf adıdır; serbest metin değildir. Boş ya da yalnızca boşluk "yok" sayılır; değer kırpılarak saklanır (Spec 0006) |
| Metadata | Kayda eşlik eden serbest anahtar/değer verisi (PostgreSQL `JSONB`) | Şemasızdır, ama maskelemeden muaf değildir |
| RootCauseAnalysis | Bir LogEntry için AI'ın ürettiği kök neden analizi | Kesin teşhis değil, **öneri**dir; insan kararını değiştirmez |
| Retention | Bir kaydın saklanma süresi; süre sonunda otomatik silinir | Yedekleme değil; silme politikasıdır |
| User | Panele giriş yapan kişi: kullanıcı adı, görünen ad, şifre hash'i ve tek bir Role (ADR 0002, Spec 0004, Spec 0022) | Log gönderen servis değildir; servisler API anahtarıyla gelir (ServiceName) |
| Permission | Sabit yetki listesinin bir öğesi: ekran başına Görüntüle ya da Yönet (ör. `log-sources.manage`) (Spec 0022, ADR 0005) | Panelden tanımlanmaz; kodla birlikte değişir. Yönet, aynı ekranın Görüntüle'sini kapsar |
| Role | Adı olan ve Permission listesinden seçim taşıyan rol; her User'ın tam olarak bir rolü vardır (Spec 0022, Spec 0023) | İki sabit rol vardır, değiştirilemez ve silinemez: Süper Admin bütün yetkilere sahiptir ve rolleri yalnızca o yönetir; "Yetkisiz" hiçbir yetki taşımaz. "Tam yetki" geçişte oluşturulan, o andaki bütün yetkileri taşıyan düzenlenebilir ve silinebilir roldür; sonradan eklenen yetkileri kendiliğinden almaz (E-2). Rol adı kırpılır, 1–50 karakterdir ve büyük/küçük harf (Türkçe i/ı dahil) duyarsız tekildir; kullanıcısı olan rol silinemez |
| MonitoredApp | Sağlığı izlenen uygulama: bir ServiceName ve bir sağlık adresi (Spec 0005) | Log göndermesi gerekmez; ServiceName log kayıtlarındakiyle birebir eşleşir |
| LogSource | API anahtarıyla log gönderen uygulama: bir ServiceName ve en fazla bir aktif anahtar (Spec 0017) | MonitoredApp'ten bağımsızdır; aynı ServiceName ikisinde de olabilir. `AIHub.Api`/`AIHub.Panel` log kaynağı olamaz. Aktif/İptal durumu anahtarlardan hesaplanır. "Son log alınma", kaynağın anahtarıyla kabul edilen en son gönderimdir; en fazla 1 dk geriden gelir, anahtar değişse de korunur (Spec 0018). Bir anahtarın ilk kullanımında AIHub, `AIHub.Api` adına tek bir "bağlandı" kaydı yazar |
| SystemActor | AIHub'ın kendi yaptığı işlemlerin "ekleyeni" (Spec 0008); sabit bir kimlik, listede görünen adı "Sistem" | Gerçek bir kullanıcı değildir, giriş yapmaz. AIHub'ın kendi kayıtları (`AIHub.Api`, `AIHub.Panel`) bununla eklenir |
| HealthStatus | İzlenen uygulamanın durumu: `Unknown` (Bilinmiyor), `Up` (Ayakta), `Down` | Art arda 3 başarısız denetim Down, tek başarı Up yapar; yeni ya da adresi değişen uygulama Unknown'dır |

## Business rules

- **BR-1:** `POST /api/logs` isteği doğrulandıktan sonra kayıt **RabbitMQ** kuyruğuna yazılır (Spec 0020, ADR 0004) ve aracı onayladıktan sonra
  `202 Accepted` döner; PostgreSQL yazımı tüketicide gerçekleşir. İstek, veritabanı yazımını
  beklemez — log gönderen mikroservis AIHub yüzünden yavaşlamaz.
- **BR-2:** Her LogEntry bir ServiceName ve bir LogLevel taşır; ikisi de boş olamaz. LogLevel dört
  tanımlı değerden biri değilse istek reddedilir (`400`).
- **BR-3:** Hassas veri **yazılmadan önce** maskelenir: Message, StackTrace ve Metadata, ingestion
  sırasında bilinen desenlere (e-posta, kimlik numarası, bearer token, bağlantı dizesi, API
  anahtarı) karşı taranır ve eşleşen kısımlar maskelenmiş olarak saklanır.
- **BR-4:** Retention süresi geçen LogEntry otomatik olarak silinir. Saklanmayan veri
  sızdırılamaz; silinmeyen log sınırsız büyüyen bir yetki yoluna dönüşür.
- **BR-5:** RootCauseAnalysis yalnızca `Error` ve `Critical` seviyeli kayıtlar için üretilir, ve
  bir öneri olarak saklanır — LogEntry'nin kendi alanlarını değiştirmez.
- **BR-6 (Spec 0022, ADR 0005):** Panel kullanıcısı yalnızca rolünün izin verdiği ekranları okur ve işlemleri
  yapar; kural backend'de her istekte uygulanır, panel yalnızca gösterir ya da gizler. Spec 0002 ve 0004'teki
  "giriş yapan her kullanıcı her şeyi görür ve yapar" kararı bu kuralla değişti.
  - Okuma Görüntüle, değişiklik Yönet yetkisi ister. Kendi bilgisini okumak ve kendi şifresini değiştirmek
    yalnızca giriş ister.
  - Rol ya da yetki değişikliği bir sonraki istekte etkilidir; yeniden giriş gerekmez.
  - Süper Admin bir kullanıcıyı yalnızca Süper Admin pasifleştirir ya da etkinleştirir.
  - Açılışta oluşturulan ilk yönetici Süper Admin'dir.
  - **Rol atama (Spec 0023, R-5, R-6; 0022 R-5'teki "panelden eklenen kullanıcı 'Tam yetki' alır" kararı bununla
    değişti):** Rolleri ve kullanıcıların rolünü yalnızca Süper Admin yönetir. Süper Admin kullanıcı eklerken rol seçmek
    zorundadır. Süper Admin olmayan kullanıcının eklediği kullanıcı "Yetkisiz" rolünü alır; rol göndermesi reddedilir
    (403). Süper Admin kendi rolünü değiştiremez; son aktif Süper Admin başka bir role alınamaz.
  - **Yeni yetkiler (Spec 0023, E-2):** Koda sonradan eklenen bir yetkiyi yalnızca Süper Admin kendiliğinden alır.
    "Tam yetki" dahil öteki roller almaz; "Tam yetki" yalnızca oluşturulduğu andaki listenin hepsini taşır. Yeni yetki
    getiren her spec, mevcut rollere verilip verilmeyeceğini kendisi karara bağlar.
  - "Yetkisiz" kullanıcı giriş yapar ama hiçbir ekranı okuyamaz; panelin buna göre sadeleşmesi Spec 0024'ün işidir.
  - **Geçiş (bu sürümün ilk açılışı):** Sistemde ilk oluşturulan aktif kullanıcı Süper Admin olur; hiç aktif kullanıcı
    yoksa ilk oluşturulan kullanıcı olur. Öteki bütün kullanıcılar "Tam yetki" rolüne alınır; kimsenin erişimi
    değişmez. Aktif Süper Admin yoksa API her açılışta bir uyarı loglar.

## Key domain invariants

- Her zaman en az bir aktif Süper Admin vardır: son aktif Süper Admin pasifleştirilemez (Spec 0022, R-10) ve başka
  bir role alınamaz (Spec 0023, R-5). Yoksa rolleri kimse yönetemez.

- Bir LogEntry saklandıktan sonra **değişmez**: düzeltme yeni bir kayıt olur, mevcut kayıt
  güncellenmez. Log, olmuş bir olayın kaydıdır; geçmiş düzenlenmez.
- Maskelenmemiş hassas veri hiçbir koşulda PostgreSQL'e, kuyruğa (RabbitMQ) veya Redis'e yazılmaz (BR-3).
- RootCauseAnalysis'in yokluğu bir hata değildir: AI servisi erişilemez olsa bile LogEntry
  yazılır ve saklanır. Analiz, ingestion'ın ön koşulu değildir.
- Terim ile kod aynı kelimeyi kullanır: yukarıdaki tablodaki bir terim koda farklı bir adla girmez.
