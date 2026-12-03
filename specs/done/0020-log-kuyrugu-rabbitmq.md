# Spec 0020 — Log kuyruğunun RabbitMQ'ya taşınması

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0020-plan.md`
- Source: İstek "3. part uygulamalardan loglar api ye geldiğinde bu isteği kuyruğa al, çok fazla aynı anda log
  gelebilir, bu nedenle kuyruktan alarak istekleri db'ye bas, buradaki transaction'ları yönet" (harun.ozdek,
  2026-12-03). Clarify kararları C-1…C-8 aşağıda; hepsi kullanıcı tarafından seçildi. Öz eleştiriden
  E-1 ve E-4 işlendi. E-2 (kuyruğa alma süre sınırı) ve E-3 (boşaltmanın bitişi) işlenmedi; plana bırakıldı.
- Design: yok — kullanıcı arayüzü yok.
- Spec onayı: harun.ozdek, 2026-12-03.
- Revizyon 1 (R-10, plan 0020 risk 1; harun.ozdek, 2026-12-03): R-7/AC-7, Spec 0008 R-3 ile çelişiyordu;
  `/health` yanıtı ayrıntı taşımaz, sebep yalnızca süreç loguna yazılır.

## Intent
Log gönderen üçüncü taraf uygulamalar aynı anda çok sayıda log gönderebilir. AIHub bu logları hızlıca kabul etmeli
ve hiçbirini kaybetmeden veritabanına yazmalıdır. Bugün kabul edilen loglar Redis Stream kuyruğuna giriyor. Bu
iş kuyruğu, ekipçe seçilen mesaj aracısı RabbitMQ'ya taşır: kabul, kayıpsızlık ve tekrarsızlık garantileri
aynen korunur, Redis yalnızca geçiş anında bekleyen logları boşaltmak için kalır. Başarı: log gönderen uygulama
hiçbir fark görmez, kabul edilen her log veritabanına tam olarak bir kez yazılır ve RabbitMQ erişilemezken
hiçbir log sessizce kaybolmaz. Bilerek yapılmayan: toplu (parti) işlemle yazma, 1.000 log/sn hedefi ve kuyruk
üst sınırı. Bunlar bu işin üzerine kurulan Spec 0021'dedir.

### Clarify kararları
- **C-1 Kuyruk:** Ingestion kuyruğu RabbitMQ'ya taşınır. Spec 0019 C-1 gereği bu karar ayrı bir ADR ile
  kayda geçer.
- **C-2 Bölünme:** İki spec. Bu spec (0020) taşımayı yapar; bugünkü kayıt başına yazma davranışı korunur.
  Spec 0021 toplu işlemle yazmayı, bozuk kaydın ayrılmasını, 1.000 log/sn hedefini ve kuyruk üst sınırını
  (aşılınca 503) ekler.
- **C-3 Geçiş:** Geçiş sürümü açıldığında Redis Stream'de bekleyen (onaylanmamış ya da okunmamış) loglar
  veritabanına yazılır. Yeni loglar yalnızca RabbitMQ'ya gider. Kabul edilmiş hiçbir log kaybolmaz (Spec 0001 R-7).
- **C-4 Erişilemezlik:** RabbitMQ'ya ulaşılamıyorsa gönderim bugün Redis için olduğu gibi "sonra yeniden dene"
  (503) alır. Backend aracı kapalıyken de açılır. `/health` RabbitMQ'yu denetler.
- **C-5 Redis:** Bu spec'te Redis yalnızca bekleyenleri boşaltmak için kalır ve `/health`'ten çıkar. Redis'in
  tamamen kaldırılması bir sonraki sürümde ayrı bir CHANGE'tir.
- **C-6 Zorunluluk:** RabbitMQ artık isteğe bağlı değildir (Spec 0019 R-5/R-6'daki "kapalı" durumu ingestion
  için geçersizleşir). Ayar eksik ya da kapalıysa backend açılışta bunu söyleyerek durur.
- **C-7 Hacim:** 1.000 log/sn hedefi Spec 0021'e aittir. Bu spec yalnızca bugünkü davranışın gerilemediğini kanıtlar.
- **C-8 Test:** Entegrasyon ve e2e testleri gerçek bir RabbitMQ konteynerine karşı çalışır.

## Requirements
- **R-1 Aynı kabul sözleşmesi:** Log gönderimi bugünkü gibi doğrulanır, anahtarla yetkilendirilir, maskelenir
  ve aynı yanıtı ("kabul edildi" ve kayıt kimliği) alır. Kabul edilen log RabbitMQ kuyruğuna girer, Redis'e
  yazılmaz. Gönderen uygulama hiçbir fark görmez. "Kabul edildi" yanıtı ancak RabbitMQ logu kalıcı olarak
  aldığını onayladıktan sonra döner; onay gelmezse gönderim R-5'teki gibi kabul edilmiş sayılmaz (E-1).
- **R-2 Kalıcılık ve tekrarsızlık:** Kabul edilen her log, kabulden sonra kısa süre içinde veritabanında
  maskelenmiş haliyle tam olarak bir kez bulunur (Spec 0001 R-6). Aynı logun kuyruktan yeniden teslim
  edilmesi ikinci bir kayıt üretmez.
- **R-3 Kayıpsızlık:** Bir log kuyruktan ancak veritabanına yazıldıktan sonra düşer. Kabul edilmiş loglar şu
  durumlarda kaybolmaz:
  - veritabanı geçici olarak erişilemezse (geri gelince yazılır);
  - backend yeniden başlarsa;
  - RabbitMQ yeniden başlarsa (Spec 0001 R-7).
- **R-4 Bozuk mesaj:** Okunamayan ya da veritabanının kalıcı olarak reddettiği bir mesaj ayrı bir ölü mesaj
  (dead-letter) yerine taşınır ve arkasındaki logların yazılmasını durdurmaz. Taşıma bir hata kaydıyla bildirilir.
- **R-5 Aracı erişilemezse:** Log güvenli biçimde kuyruğa alınamıyorsa gönderim kabul edilmiş sayılmaz ve
  "sonra yeniden dene" yanıtı alır (Spec 0001 R-8). Yanıtta iç sistem ayrıntısı bulunmaz. Aracı geri gelince
  sonraki gönderimler backend yeniden başlatılmadan kabul edilir; kuyruktaki loglar da yazılmaya devam eder.
- **R-6 Açılış:** Backend, RabbitMQ erişilemezken de açılır; panel ve diğer işlevler çalışır.
- **R-7 Sağlık:** `/health` RabbitMQ'ya erişilemiyorsa sağlıksız döner. Yanıt ayrıntı taşımaz (Spec 0008 R-3);
  sebep yalnızca süreç loguna yazılır. Redis artık `/health`'te denetlenmez.
- **R-8 Zorunlu ayar:** RabbitMQ ayar bölümü yoksa ya da kapalıysa backend açılışta, log kabulünün RabbitMQ
  gerektirdiğini söyleyen bir hatayla durur. Geçersiz alan davranışı Spec 0019 R-7'deki gibidir. Hata
  mesajı şifreyi içermez.
- **R-9 Geçiş boşaltması:** Backend açıldığında Redis Stream'de bekleyen loglar veritabanına tam olarak bir
  kez yazılır ve Redis'ten silinir. Redis'teki dead-letter kayıtları yerinde bırakılır. Redis yapılandırılmamışsa
  ya da erişilemezse boşaltma açılışı ve log kabulünü engellemez; erişilemiyorsa yeniden denenir.
- **R-10 Korunan davranış:** Spec 0018'deki ilk bağlantı kaydı ve "Son log alınma" bilgisi aynı yoldan,
  değişmeden çalışır. Panelin log ekranları değişmez.
- **R-11 Sır sızmaz:** RabbitMQ şifresi hiçbir log satırında, hata yanıtında, açılış mesajında ya da `/health`
  yanıtında görünmez.
- **R-12 Belgelenmiş:** Geliştirici belgesi şunları anlatır: RabbitMQ'nun artık zorunlu olduğu ve yerelde nasıl
  açılacağı, geçiş boşaltmasının ne yaptığı, ölü mesajların nerede inceleneceği.

## User experience
none — no user interface. Panelde değişen bir şey yoktur.

## Constraints & out of scope
- **ADR:** Ingestion kuyruğunun Redis Stream'den RabbitMQ'ya taşınması bir ADR ile kayda geçer. ADR PLAN
  aşamasında yazılır ve BUILD'den önce kabul edilir (Spec 0019 C-1).
- **Spec 0019 ile ilişki (E-4):** Spec 0019'un R-6'sı ve AC-6/AC-7'si (RabbitMQ ayar bölümü yokken ya da
  kapalıyken backend açılır) bu spec'le geçersizleşir; yerini R-8 ve AC-8 alır. Bu davranışı kanıtlayan
  testler yeni davranışa göre değiştirilir. Spec 0019 dosyası `specs/done/`'da değişmeden kalır.
- **Sıra:** Logların veritabanına yazılma sırası garanti edilmez. Kayıtlar kendi zamanlarını taşır; panel
  zamana göre sıralar.
- **Gecikme:** Normal koşulda kabulden yazıma 5 saniye sınırı (Spec 0001) korunur.
- **Ortam:** Yerel geliştirme ve test. Üretim dağıtımı, kümeleme ve TLS kapsam dışıdır (Spec 0019).
- **Out of scope:** toplu işlemle yazma, 1.000 log/sn hedefi ve kuyruk üst sınırı (Spec 0021); Redis'in
  tamamen kaldırılması (sonraki sürümde CHANGE); birden çok tüketici örneği ile ölçekleme; ölü mesajları
  yeniden işleme aracı; panelde kuyruk görünümü; Redis'teki dead-letter kayıtlarının taşınması.
- **Split:** Önerildi ve kabul edildi: 0020 (taşıma) → 0021 (toplu yazma ve kuyruk sınırı).

## Acceptance criteria
- [x] AC-1 — Geçerli bir log gönderimi bugünkü yanıtı alır (202 ve kimlik) ve log veritabanında maskelenmiş
  haliyle bir kez bulunur. Log Redis Stream'e yazılmaz. 202 döndüğü anda log RabbitMQ'da kalıcı olarak
  bulunur. (R-1, R-2)
- [x] AC-2 — Aynı mesaj kuyruktan ikinci kez teslim edilirse veritabanında tek kayıt kalır. (R-2)
- [x] AC-3 — Veritabanı erişilemezken kabul edilen loglar, veritabanı geri gelince her biri tam olarak bir kez
  yazılır. (R-3)
- [x] AC-4 — Kuyrukta yazılmamış loglar varken backend yeniden başlatılırsa ya da RabbitMQ yeniden başlatılırsa
  bu logların her biri sonunda veritabanında bir kez bulunur. (R-3)
- [x] AC-5 — Okunamayan bir mesaj ve kalıcı veri hatası veren bir log ölü mesaj yerine taşınır, hata kaydı
  yazılır; arkalarından gelen geçerli loglar yazılır. (R-4)
- [x] AC-6 — RabbitMQ durdurulmuşken gönderim "sonra yeniden dene" yanıtı alır; yanıtta iç ayrıntı ve şifre
  yoktur ve veritabanına kayıt eklenmez. RabbitMQ yeniden başlatılınca sonraki gönderim backend yeniden
  başlatılmadan kabul edilir ve yazılır. (R-5, R-11)
- [x] AC-7 — Backend RabbitMQ kapalıyken açılır. Bu durumda `/health` sağlıksız döner ve yanıt ayrıntı
  taşımaz. RabbitMQ çalışırken ve Redis kapalıyken `/health` sağlıklı döner. (R-6, R-7)
- [x] AC-8 — RabbitMQ ayar bölümü yokken ve RabbitMQ kapalıyken açılış, log kabulünün RabbitMQ gerektirdiğini
  söyleyen ve şifre değerini içermeyen bir hatayla durur. (R-8, R-11)
- [x] AC-9 — Açılışta Redis Stream'de hem okunmamış hem de onaylanmamış loglar varsa, bunların her biri
  veritabanına bir kez yazılır ve Redis'ten silinir; dead-letter kayıtları yerinde kalır. Redis
  erişilemezken açılış ve log kabulü çalışır. (R-9)
- [x] AC-10 — Spec 0018'in ilk bağlantı kaydı ve "Son log alınma" testleri yeni yolla değişmeden geçer;
  mevcut testlerin tamamı geçer. (R-10)

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (Revizyon 1, R-10: `/health` yanıtı ayrıntı taşımaz; Spec 0008 R-3 ile çelişki giderildi) |
| Fix rounds | 2 |
| Review findings: real / noise | 8 / 3. R1 real: F-1, F-2, F-3, F-4, N-1, N-2, N-3; R1 noise: N-4, N-5. R2 real: NIT-1 (investigate ile doğrulandı). R3 noise: test nit'i. |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |

## VERIFY ve ship kararları (harun.ozdek, 2026-12-03)
Ayrıntılı triage kayıtları için plana bakın: `specs/plans/0020-plan.md`, "Review 1/2 triage" ve "Review 3" bölümleri.

- **Kanıt:** HEAD a220dd3'te tam check `CHECK GREEN (full, 9 steps, 1200 s)`: entegrasyon 267, e2e 138. Sonraki commit'ler yalnızca plan ve spec belgelerini değiştirdi.
- **Testlerin gerçek kanıt olduğu, kod kasıtlı olarak bozularak doğrulandı (geçici kopyada, commit'lenmedi):**
  - Mesajlar kalıcı olmayan hale getirildi → `AC1_202_dondugunde…` ve `AC4_RabbitMQ_yeniden_baslarsa…` kırmızıya döndü.
  - Geçici depo hatasında mesaj onaylatıldı → `AC4_Backend_…` kırmızıya döndü.
- **G-1 (kabul, kanıt sınırı):** AC-3 testi veritabanını duraklatıyor. Bu durumda yazma askıda kalır ve DB geri gelince tamamlanır. "Hata → mesajı onaylamadan yeniden dene" yolunu AC-4 backend testi kanıtlıyor. İki test birlikte AC-3'ün davranışını kapsıyor.
- **İzlenecekler (Spec 0021 ve sonrası):**
  - Toplu işlemle yazma, 1.000 log/sn hedefi ve kuyruk üst sınırı.
  - Yalnızca SQLSTATE 22'nin kalıcı hata sayılması (review 1 N-5).
  - Redis'in tamamen kaldırılması (CHANGE).
