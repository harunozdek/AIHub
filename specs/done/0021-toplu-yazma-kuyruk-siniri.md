# Spec 0021 — Logların toplu işlemle yazılması ve kuyruk üst sınırı

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0021-plan.md`
- Source: İstek "3. part uygulamalardan loglar api ye geldiğinde bu isteği kuyruğa al, çok fazla aynı anda log
  gelebilir, bu nedenle kuyruktan alarak istekleri db'ye bas, buradaki transaction'ları yönet" (harun.ozdek,
  2026-12-03). İsteğin ikinci yarısıdır: kuyruğun RabbitMQ'ya taşınması Spec 0020'de ship edildi (0020 C-2).
  0020 clarify kararları: toplu işlem ve bozuk kaydın ayrılması, 1.000 log/sn hedefi, üst sınır aşılınca 503.
  0021 clarify kararları C-1…C-4 aşağıdadır; hepsi önerildiği gibi seçildi. Öz eleştiriden E-1 (sınırın tanımı)
  ve E-2 (AC-9 ifadesi) işlendi; E-3 (ölçümün kararlılığı) ve E-4 (sınır yanıtının ayrımı) işlenmedi.
- Design: yok — kullanıcı arayüzü yok.
- Spec onayı: harun.ozdek, 2026-12-03.
- Revizyon 1 (R-08, plan 0021 risk 1; harun.ozdek, 2026-12-03): sınır uygulamada, önbellekli derinlik denetimiyle
  uygulanır; R-5'e "en çok ≤ 100 ms içinde gelenler kadar aşılabilir" notu eklendi.

## Intent
Log gönderen üçüncü taraf uygulamalar aynı anda çok sayıda log gönderebilir. AIHub bu yükte logları hızlıca
kabul etmeli, kuyruktan tek tek değil partiler hâlinde ve her partiyi tek bir veritabanı işleminde yazmalıdır.
Partideki bozuk bir kayıt partinin geri kalanını engellememelidir. Kuyruk sınırsız büyüyüp sistemi tıkamamalıdır:
belirlenen derinlik aşılınca yeni gönderimler "sonra yeniden dene" yanıtı alır, kabul edilmiş hiçbir log silinmez.
Başarı: saniyede 1.000 log sürekli geldiğinde kabul hızlı kalır, kuyruk geride kalmaz ve her log veritabanına tam
olarak bir kez yazılır. Bilerek yapılmayanlar: birden çok AIHub örneğiyle ölçekleme, tek istekte birden çok log
gönderimi, Redis'in kaldırılması ve kalıcı hata sınıflarının genişletilmesi.

### Clarify kararları
- **C-1 Parti:** Bir parti 200 loga ulaşınca ya da partinin ilk logundan 250 ms geçince (hangisi önce olursa)
  yazılır. İki değer de yapılandırılabilir.
- **C-2 Kuyruk üst sınırı:** 1.000.000 log (varsayılan, yapılandırılabilir). Sınır log sayısıyla ölçülür.
  1.000 log/sn'de yaklaşık 16 dakikalık bir veritabanı kesintisini karşılar.
- **C-3 Ölçüm:** Tam profilde, gerçek konteynerlere karşı 10 sn boyunca saniyede 1.000 log (toplam 10.000)
  HTTP ile gönderilir. Başarı koşulları: hepsi kabul edilir, kabul süresinin p95'i 200 ms altındadır, son
  gönderimden sonra 10 sn içinde hepsi veritabanındadır ve her biri tek kayıttır.
- **C-4 Kalıcı hata sınıfları:** Kapsam dışı. Kalıcı hata yine yalnızca veri hatası sınıfıdır (0020 review N-5,
  ayrı iş).

## Requirements
- **R-1 Toplu yazma:** Kuyruktaki loglar partiler hâlinde yazılır. Bir partinin kayıtları tek bir veritabanı
  işleminde yazılır: işlem ya tamamlanır ya hiç iz bırakmaz. Bir parti en çok yapılandırılan parti boyutu kadar
  log taşır.
- **R-2 Bekleme sınırı:** Az log geldiğinde parti dolmayı süresiz beklemez; partinin ilk logundan yapılandırılan
  bekleme süresi geçince eldekiler yazılır. Kabulden yazıma 5 saniye sınırı (Spec 0001) korunur.
- **R-3 Kayıpsızlık ve tekrarsızlık:** Bir partinin logları kuyruktan ancak parti veritabanına yazıldıktan sonra
  düşer. Veritabanı geçici olarak erişilemezse ya da backend parti ortasında kapanırsa partinin hiçbir logu
  kaybolmaz ve hiçbiri iki kez yazılmaz (Spec 0020 R-2, R-3).
- **R-4 Bozuk kaydın ayrılması:** Bir parti, içindeki bir kaydın kalıcı veri hatası yüzünden yazılamazsa partinin
  geçerli logları yine yazılır. Yalnızca bozuk kayıt ölü mesaj kuyruğuna taşınır ve bir hata kaydıyla bildirilir.
  Okunamayan mesajlar da partiyi engellemez (Spec 0020 R-4).
- **R-5 Kuyruk üst sınırı:** Kuyrukta bekleyen log sayısı yapılandırılan sınıra ulaşmışsa (E-1: yalnızca henüz
  tüketiciye verilmemiş loglar sayılır; tüketicinin elinde onay bekleyenler sayılmaz) yeni gönderim kabul
  edilmez ve "sonra yeniden dene" yanıtı alır (Spec 0001 R-8). Yanıtta iç ayrıntı bulunmaz. Kuyruktaki loglar
  silinmez. Kuyruk sınırın altına inince gönderimler yeniden kabul edilir. Sınır yaklaşıktır: en çok kısa bir
  süre (≤ 100 ms) içinde gelen gönderimler kadar aşılabilir (Revizyon 1).
- **R-6 Yapılandırma:** Parti boyutu, bekleme süresi ve kuyruk üst sınırı yapılandırılabilir. Varsayılanlar
  200 log, 250 ms ve 1.000.000 logdur. Geçersiz bir değer (sıfır ya da negatif) açılışı alan adını söyleyen
  bir hatayla durdurur.
- **R-7 Hedef verim:** 10 saniye boyunca saniyede 1.000 log gönderildiğinde her gönderim kabul edilir, kabul
  süresinin p95'i 200 ms altındadır, son gönderimden sonra 10 saniye içinde hepsi veritabanındadır ve her biri
  tek kayıttır.
- **R-8 Korunan davranış:** Spec 0020'nin bütün davranışları (aracı onayı, 503, ölü mesajlar, sağlık, geçiş
  boşaltması) ve Spec 0018'in ilk bağlantı kaydı değişmeden çalışır.
- **R-9 Belgelenmiş:** Geliştirici belgesi parti ayarlarını, kuyruk üst sınırını, sınıra ulaşıldığında ne
  olduğunu ve sınırı değiştirmenin yolunu anlatır.

## User experience
none — no user interface. Panelde değişen bir şey yoktur.

## Constraints & out of scope
- **Ortam:** Ölçüm yerel geliştirme makinesinde, test konteynerlerine karşıdır; üretim kapasite planlaması
  kapsam dışıdır.
- **Sıra:** Yazım sırası garanti edilmez (Spec 0020).
- **Out of scope:** birden çok AIHub örneği ya da tüketici ölçeklemesi; tek istekte birden çok log (toplu
  gönderim API'si); kalıcı hata sınıflarının genişletilmesi (C-4); Redis'in kaldırılması; panelde kuyruk
  görünümü; ölü mesajları yeniden işleme.
- **Split:** Gerekmez — tek yetenek (yük altında güvenli yazım), 9 kriter.

## Acceptance criteria
- [x] AC-1 — Kuyrukta aynı anda bekleyen 450 log en az üç partide yazılır; bir partinin bütün kayıtları aynı
  veritabanı işleminde, hiçbir parti 200'den fazla kayıt içermez ve her log tek kayıttır. (R-1)
- [x] AC-2 — Sakin bir anda gönderilen tek log, partinin dolması beklenmeden en geç 1 saniye içinde
  veritabanındadır. (R-2)
- [x] AC-3 — İçinde kalıcı veri hatası veren bir kayıt ve okunamayan bir mesaj bulunan bir partide geçerli
  loglar yazılır; bozuk kayıt ve okunamayan mesaj ölü mesaj kuyruğundadır, hata kaydı yazılır, hiçbir geçerli
  log kaybolmaz ya da iki kez yazılmaz. (R-4)
- [x] AC-4 — Veritabanı bir parti yazılırken erişilemezse partinin hiçbir logu kaybolmaz; veritabanı geri
  gelince her biri tam olarak bir kez yazılır. (R-3)
- [x] AC-5 — Backend bir partiyi onaylamadan kapanırsa, yeniden başladığında partinin her logu tam olarak bir kez
  veritabanındadır. (R-3)
- [x] AC-6 — Kuyruk sınıra ulaşmışken gönderim "sonra yeniden dene" yanıtı (Retry-After ile) alır; yanıtta iç
  ayrıntı yoktur ve kuyruktaki log sayısı değişmez. Kuyruk boşalınca aynı host yeniden başlatılmadan gönderimi
  kabul eder ve log yazılır. (R-5)
- [x] AC-7 — Parti boyutu, bekleme süresi ya da kuyruk üst sınırı sıfır veya negatifken açılış, alanın adını
  söyleyen bir hatayla durur; ayar verilmezse varsayılanlar 200 log, 250 ms ve 1.000.000 logdur. (R-6)
- [x] AC-8 — 10 saniye boyunca saniyede 1.000 log (toplam 10.000) gönderildiğinde hepsi kabul edilir, kabul
  süresinin p95'i 200 ms altındadır, son gönderimden sonra 10 saniye içinde 10.000'inin hepsi veritabanındadır ve
  her biri tek kayıttır. (R-7)
- [x] AC-9 — Spec 0020 ve 0018 testlerinin davranış iddiaları değişmeden geçer (test altyapısı, ör. bekleme
  süreleri, değişebilir; iddia gevşetilmez — E-2); mevcut testlerin tamamı geçer. (R-8)

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (Revizyon 1, R-08: kuyruk sınırı uygulamada, yaklaşık ≤ 100 ms) |
| Fix rounds | 2 |
| Review findings: real / noise | 10 / 2. R1 real: F-1, F-2, F-3, F-4, N-1, N-2, N-3, N-4; R1 noise: N-5. R2 real: F-1, F-2. R3 noise: N-1. |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |

## VERIFY ve ship kararları (harun.ozdek, 2026-12-04)
Ayrıntılı triage kayıtları için plana bakın: `specs/plans/0021-plan.md`, "Review 1/2 triage" ve "Review 3" bölümleri.

- **Kanıt:** HEAD 78c8b25'te tam check `CHECK GREEN (full, 9 steps, 1242 s)`: entegrasyon 279, e2e 138. Sonraki commit'ler yalnızca plan ve spec belgelerini değiştirdi.
- **Yük ölçümü (AC-8):** gönderim hızı 1.000/sn; kabul p95 8 ms, p50 5 ms, en uzun 32 ms; son yanıtta 10.000 logun tümü DB'deydi.
- **Kasıtlı bozma denemeleri** (geçici kopyada, commit'lenmedi):
  - Parti kayıt kayıt yazıldı → `AC1_*` kırmızıya döndü (450 ayrı işlem).
  - Kuyruk sınırı devre dışı bırakıldı → `KuyrukSiniriTestleri`'nin iki testi de kırmızıya döndü.
- **G-1 (kabul, kanıt sınırı):** Yük testi istekleri süreç içi HTTP ile (`WebApplicationFactory` TestServer, Kestrel ve ağ yok) gönderir. Anahtar sorgusu, RabbitMQ onayı ve PostgreSQL gerçek konteynerlerdir. Ölçülen p95 (8 ms) ile eşik (200 ms) arasındaki fark ağ katmanını karşılar.
- **G-2 (kabul, kanıt sınırı):** Sınır testleri önbellek süresini 0'a çeker ve sınırı kesin davranışla sınar. Üretimdeki 100 ms önbellekle oluşan küçük aşım payı (Revizyon 1) otomatik testte ayrıca ölçülmez; kodda ve belgelerde anlatılır.
- **İzlenecekler:** Yalnızca SQLSTATE 22'nin kalıcı hata sayılması (0020 review N-5, C-4); Redis'in tamamen kaldırılması (CHANGE).
