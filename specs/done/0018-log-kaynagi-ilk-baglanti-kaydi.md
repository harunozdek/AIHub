# Spec 0018 — Log kaynakları: ilk bağlantı kaydı ve son log alınma

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0018-plan.md`
- Source: Spec 0017'nin split'i (E-8). İstek: "log geldiğinde bu keyle oturum açma logu yazacak"
  (harun.ozdek, 2026-11-30). Clarify kararı C-2 ve self-critique E-7 (0017'de kayıtlı) burada geçerlidir.
- Bağımlılık: Spec 0017 (Log kaynakları ekranı ve anahtar yönetimi). 0017 ship edilmeden planlanmaz.
- Design: yok; 0017'deki "Log kaynakları" ekranına bir sütun eklenir.
- Spec onayı: harun.ozdek, 2026-11-30 (0017 ile birlikte onaylandı).
- Revizyon 1 (R-08, plan 0018 risk 1; harun.ozdek, 2026-12-01): 0017'nin ekranı tablo değil kart listesi.
  "Son log alınma" bir tablo sütunu değil, karttaki etiket/değer çifti; Accessibility ve AC-6'nın ifadesi
  buna göre düzeltildi. Davranış değişmedi.

## Intent
Operasyon ekibi, anahtar verdiği uygulamanın gerçekten bağlanıp log gönderdiğini görmek istiyor. Bir
anahtarla ilk log kabul edildiğinde AIHub kendi adına tek bir "bağlandı" kaydı yazar; "Log kaynakları"
ekranında her kaynağın son log alınma zamanı görünür. Her gelen log için ek kayıt yazılmaz ve log kabulü
bu iş yüzünden yavaşlamaz ya da reddedilmez.

## Requirements
- **R-1 İlk bağlantı kaydı:** Bir anahtarla ilk gönderim kabul edildiğinde AIHub, `AIHub.Api`
  ServiceName'iyle, `Info` seviyesinde, "<ServiceName> uygulaması API anahtarıyla bağlandı." mesajlı
  tek bir log kaydı yazar.
  - Aynı anahtarla sonraki gönderimler — aynı anda gelenler dahil (E-7) — yeni bağlantı kaydı üretmez.
  - Yenilenen anahtarın ilk kullanımı yeni bir bağlantı kaydı üretir.
  - Kayıt Loglar ekranında diğer kayıtlar gibi görünür; ham anahtar ya da anahtarın bir parçası
    kayıtta yer almaz.
  - Bu spec'ten önce kullanılmış anahtarlar için geriye dönük kayıt yazılmaz; ilk kabul edilen
    gönderimleri bu spec'ten sonraysa kayıt yazılır.
- **R-2 Son log alınma:** Her kaynak için o kaynağın anahtarıyla kabul edilen en son gönderimin zamanı
  tutulur ve "Log kaynakları" ekranında "Son log alınma" olarak görünür. Değer en fazla 1 dakika geriden
  gelebilir. Hiç log gelmemişse "Henüz log gelmedi" yazar. Anahtar yenilense ya da iptal edilse de değer
  korunur.
- **R-3 Kabulü etkilemez:** Bağlantı kaydının ya da son log alınma zamanının yazılamaması asıl
  gönderimin kabulünü engellemez ve kabul yanıtını geciktirmez (0001 BR-1).

## User experience
- **Flow:** Uygulama anahtarla ilk logu gönderir → Loglar ekranında `AIHub.Api` bağlantı kaydı görünür →
  "Log kaynakları" ekranı yenilenince "Son log alınma" dolar.
- **States:** "Son log alınma" sütunu: zaman (panelin saat diliminde, dakika hassasiyetinde) ya da
  "Henüz log gelmedi". Ekranın diğer durumları 0017'deki gibidir.
- **Design reference:** yok — 0017 ekranına bir sütun.
- **Accessibility:** "Son log alınma" etiketi ve değeri, karttaki öteki alanlar gibi etiket/değer çifti
  olarak ekran okuyucuya birlikte okunur; 320 px'te taşma yoktur; açık/koyu temada axe ihlali yoktur.

## Constraints & out of scope
- Her gönderim için bağlantı/oturum kaydı (C-2) kapsam dışı.
- Gönderim hacmi, son kullanım istatistiği, grafik kapsam dışı.
- Rate limiting kapsam dışı.

## Acceptance criteria
- [x] AC-1 — Bir anahtarla ilk kabul edilen gönderimden sonra Loglar ekranında `AIHub.Api`
  ServiceName'li, `Info` seviyeli, "<ServiceName> uygulaması API anahtarıyla bağlandı." mesajlı tek bir
  kayıt bulunur; aynı anahtarla 2. ve 3. gönderim yeni bağlantı kaydı üretmez. Kayıtta anahtarın hiçbir
  parçası yoktur.
- [x] AC-2 — Aynı yeni anahtarla aynı anda gönderilen 10 ilk gönderimden sonra tam bir bağlantı kaydı
  bulunur.
- [x] AC-3 — Anahtar yenilendikten sonra yeni anahtarla ilk gönderim yeni bir bağlantı kaydı üretir.
- [x] AC-4 — Gönderimden en geç 1 dakika sonra kaynağın "Son log alınma" değeri o gönderimin zamanını
  (dakika hassasiyetinde) gösterir; hiç log gelmemiş kaynakta "Henüz log gelmedi" yazar; anahtar iptal
  edildikten sonra değer korunur.
- [x] AC-5 — Bağlantı kaydı ya da "Son log alınma" yazılamazken geçerli gönderim yine kabul edilir ve
  kabul yanıtı bu yazımı beklemez.
- [x] AC-6 — "Son log alınma" alanı açık/koyu temada axe ihlali üretmez ve 320 px'te taşmaz.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (Revizyon 1, R-08: "Son log alınma" tablo hücresi değil, kart alanı) |
| Fix rounds | 2 |
| Review findings: real / noise | 9 / 1. R1: F-1, F-2, F-3, N-1, N-2, N-3. R2: N-a, N-b. R3: test sırası nit'i noise. |
| Regressions introduced | 0. BUILD'de bulunup aynı adımda düzeltildi: bağlantı işlem bitince kapanıyordu; testlerde kapanıştaki son boşaltma hata veriyordu. |
| Bugs escaped to production | 0 |

## VERIFY ve ship kararları (harun.ozdek, 2026-12-02)
Ayrıntılı triage kayıtları için plana bakın: `specs/plans/0018-plan.md`, "Review 1/2 triage" ve "Review 3" bölümleri.

- **Kanıt:** HEAD bf436c4'te tam check `CHECK GREEN (full, 9 steps, 1118 s)`: entegrasyon 253, e2e 136. Ekran görüntüleri VERIFY'da sohbette gösterildi.
- **G-1 (kabul):** "En geç 1 dakika", gerçek bir 30 sn'lik turla ölçülmedi; yapılandırma, açılış doğrulaması ve boşaltma testleriyle kanıtlandı. Bir boşaltma başarısız olursa gecikme 1 dakikayı aşabilir (plan, review 1 N-1).
- **G-2 (kabul, 0018 dışı):** 320 px'te üst menü taşıyor. Bu, 0017'de kayda geçen ve her ekranda var olan menü sorunu; ayrı bir CHANGE olarak ele alınacak. 0018'in alanı 320 px'e sığıyor.
- **G-3 (kabul):** `KeyUsageFlusher`'ın zamanlayıcı döngüsü için ayrı bir .NET testi yok. Döngü e2e'de çalışıyor (AC-4 ve AC-6 testleri değeri ancak servis boşaltınca görebiliyor). Kapanış davranışını fabrika kapanışında koşan bütün entegrasyon testleri dolaylı olarak sınıyor.
