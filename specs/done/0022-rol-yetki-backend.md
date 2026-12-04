# Spec 0022 — Rol ve yetki modeli, Süper Admin ve backend koruması

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0022-plan.md`
- Source: İstek "uygulama rol ve yetkilendirme mekanizması kur, en üst rol superadmin olsun, bu role sahip bir kişi
  dinamik rol tanımlaması yapsın ve frontend bu rol mekanizmasına göre sisteme giren kişinin yetkisine göre hangi
  sayfalara girebileceğini, ne işlemlere yetkisi olduğunu yöneten bir mekanizma oluştur" (harun.ozdek, 2026-12-04).
  Clarify kararları C-1…C-7 aşağıda; hepsi kullanıcı tarafından seçildi. Öz eleştiriden E-1, E-2 ve E-3 işlendi.
- Design: yok — bu spec'in kullanıcı arayüzü yok (rol ekranı 0023'te, panelde gösterme ve gizleme 0024'te).
- Spec onayı: harun.ozdek, 2026-12-04.

## Intent
Yöneticiler panele giren herkesin her şeyi görüp her şeyi yapabilmesini istemiyor (Spec 0002 ve 0004'teki "herkes
her şeyi görür" kararı bu işle değişir). En üstte sabit bir Süper Admin rolü olur. Öteki roller Süper Admin
tarafından tanımlanır ve her rol, ekran başına "görüntüle" ve "yönet" yetkilerinden bir seçim taşır. Bu spec işin
temelidir: rol ve yetki modeli, Süper Admin, mevcut kullanıcıların geçişi ve backend'in her panel isteğinde yetkiyi
uygulaması. Başarı: yetkisi olmayan bir kullanıcı API'yi doğrudan çağırsa da işlemi yapamaz. Geçişten sonra bugünkü
kullanıcıların erişimi değişmez. Panel, giriş yapan kişinin rolünü ve yetkilerini öğrenebilir. Bilerek
yapılmayanlar: rol yönetimi ekranı ve kullanıcıya rol atama (Spec 0023), panelde menü, sayfa ve düğmelerin yetkiye
göre gösterilmesi (Spec 0024), veri düzeyinde kısıtlama, harici kimlik sağlayıcısından rol eşleme ve yetki
değişikliklerinin denetim geçmişi.

### Clarify kararları
- **C-1 Model:** Süper Admin rolü sabittir. Öteki roller dinamiktir: Süper Admin oluşturur, adlandırır ve yetki
  seçer (seçim ekranı 0023'te). Yetkiler ekran bazındadır. Backend'de her panel endpoint'i bir yetkiye bağlıdır ve
  yetkisiz istek reddedilir.
- **C-2 Ayrıntı:** Ekran başına iki yetki vardır: Görüntüle (sayfaya girer, okur) ve Yönet (ekler, değiştirir,
  siler). Yalnızca okunan ekranlarda (Dashboard, Loglar) yalnızca Görüntüle vardır.
- **C-3 Rol sayısı:** Her kullanıcının tam olarak bir rolü vardır.
- **C-4 Süper Admin:** İlk yönetici hesabı Süper Admin'dir.
  - Süper Admin rolü düzenlenemez ve silinemez; bugünkü ve gelecekteki bütün yetkilere sahiptir.
  - Rolleri yalnızca Süper Admin yönetir ve Süper Admin rolünü yalnızca Süper Admin atar.
  - Son aktif Süper Admin pasifleştirilemez.
- **C-5 Geçiş:** Geçişte bütün ekranlarda Görüntüle ve Yönet yetkisi olan, düzenlenebilir bir "Tam yetki" rolü
  oluşturulur. İlk yönetici dışındaki mevcut kullanıcılar bu role alınır; bugünkü erişimleri değişmez ama rolleri
  yönetemezler.
- **C-6 Etki anı:** Rol ya da yetki değişikliği bir sonraki istekte etkilidir; yeniden giriş gerekmez.
- **C-7 Bölünme:** Üç spec: 0022 (bu spec: model, Süper Admin, geçiş, backend koruması, panelin yetkileri
  öğrenmesi), 0023 (rol yönetimi ekranı, kullanıcıya rol atama), 0024 (panelde yetkiye göre gösterme ve gizleme).

## Requirements
- **R-1 Yetki listesi:** Sistem sabit bir yetki listesi tanır. Her yetkinin kalıcı bir kodu ve Türkçe bir adı
  vardır:

  | Ekran | Görüntüle | Yönet |
  |---|---|---|
  | Dashboard | var | — |
  | Loglar | var | — |
  | İzlenen uygulamalar | var | var |
  | Log kaynakları | var | var |
  | Kullanıcılar | var | var |

  Yönet yetkisi, aynı ekranın Görüntüle yetkisini de kapsar. Kullanıcılar: Görüntüle kullanıcı listesini okur;
  Kullanıcılar: Yönet kullanıcı ekler, pasifleştirir ve etkinleştirir. Rol atama bu yetkiye dahil değildir; rolleri
  ve atamayı yalnızca Süper Admin yapar (0023) (E-3).
- **R-2 Roller:** Bir rolün adı ve bu listeden seçilmiş yetkileri vardır. Rol adları büyük/küçük harf duyarsız
  olarak tekildir. Her kullanıcının tam olarak bir rolü vardır.
- **R-3 Süper Admin:** Sabit bir Süper Admin rolü vardır. Bu rol listedeki ve sonradan eklenecek bütün yetkilere
  sahiptir; yalnızca bu rol rolleri yönetebilir. Süper Admin rolü değiştirilemez ve silinemez.
- **R-4 Geçiş:** Bu sürüm ilk açıldığında:
  - sistemde ilk oluşturulan aktif kullanıcı Süper Admin olur. Hiç aktif kullanıcı yoksa ilk oluşturulan kullanıcı
    Süper Admin olur ve durum süreç loguna yazılır (E-1);
  - öteki bütün kullanıcılar, bütün yetkileri taşıyan "Tam yetki" rolüne alınır.

  Geçişten sonra Süper Admin dışındaki hiçbir kullanıcının erişimi daralmaz ya da genişlemez.
- **R-5 Yeni kurulum ve yeni kullanıcı:**
  - Hiç kullanıcı yokken açılışta oluşturulan ilk yönetici (Spec 0004 R-6) Süper Admin olur.
  - Kullanıcılar ekranından eklenen yeni kullanıcı, rol seçimi 0023'te gelene kadar "Tam yetki" rolünü alır.
- **R-6 Backend koruması:**
  - Her panel isteği, istenen işlemin yetkisi giriş yapan kullanıcının rolünde varsa yapılır.
  - Giriş yapmış ama yetkisi olmayan kullanıcı 403 alır. Yanıtın başlığı sabittir: "Bu işlem için yetkiniz yok."
    Hangi yetkinin eksik olduğu yanıta değil, yalnızca süreç loguna yazılır (E-2). İşlem yapılmaz.
  - Giriş yapmamış istek bugünkü gibi 401 alır.
  - Okuma işlemleri ilgili ekranın Görüntüle yetkisini, değiştiren işlemler Yönet yetkisini ister.
  - Kullanıcının kendi şifresini değiştirmesi ve kendi bilgilerini (rol ve yetkiler dahil) okuması yalnızca giriş
    ister.
  - Log kabulü (`POST /api/logs`, API anahtarıyla) ve sağlık adresi bu modelin dışındadır ve değişmez.
- **R-7 Eksiksiz eşleme:** Her panel endpoint'i ya bir yetkiye bağlıdır ya da açıkça "yalnızca giriş" olarak
  işaretlidir. İkisi de olmayan bir endpoint otomatik testte yakalanır; böylece yeni eklenen bir endpoint
  korumasız kalamaz.
- **R-8 Hemen etkili:** Bir kullanıcının rolü ya da rolün yetkileri değişince bir sonraki istek yeni yetkiyle
  değerlendirilir; yeniden giriş gerekmez (C-6).
- **R-9 Panelin öğrenmesi:** Giriş yapan kullanıcı kendi rolünü (adı, Süper Admin olup olmadığı) ve sahip olduğu
  yetki kodlarının tam listesini okuyabilir. Süper Admin için liste bütün yetkileri içerir.
- **R-10 Süper Admin'in korunması:**
  - Süper Admin olmayan bir kullanıcı (Kullanıcılar: Yönet yetkisi olsa bile) bir Süper Admin kullanıcıyı
    pasifleştiremez ve etkinleştiremez; 403 alır.
  - Son aktif Süper Admin pasifleştirilemez; istek, sebebini söyleyen bir hatayla reddedilir.
- **R-11 Belgelenmiş:** Yetki listesi, endpoint ↔ yetki eşlemesi, Süper Admin kuralları ve geçiş, `docs/domain.md`
  ve `docs/architecture.md`'de anlatılır. Spec 0002/0004'teki "herkes her şeyi görür" kararının değiştiği
  belirtilir.

## User experience
none — no user interface. Panelde bu spec'le görünür bir değişiklik olmaz: geçişten sonra herkesin erişimi aynı
kalır (R-4). Rol ekranı 0023'te, yetkiye göre gösterme ve gizleme 0024'te gelir.

## Constraints & out of scope
- **Karar değişikliği:** Spec 0002 ve 0004'teki "giriş yapan her kullanıcı her şeyi görür ve yapar" kararı bu
  spec'le değişir. Spec dosyaları `specs/done/`'da değişmeden kalır; değişiklik `docs/domain.md`'ye ve bir ADR'ye
  yazılır.
- **Out of scope:** rol oluşturma, düzenleme, silme ve kullanıcıya rol atama arayüzü ve API'si (0023); panelde
  yetkiye göre gösterme ve gizleme (0024); veri düzeyinde kısıtlama (ör. yalnızca belirli uygulamaların logları);
  harici kimlik sağlayıcısından rol eşleme; yetki değişikliklerinin denetim geçmişi; API anahtarlarına rol verilmesi.
- **Split:** C-7 ile kabul edildi: 0022 → 0023 → 0024.

## Acceptance criteria
- [x] AC-1 — Geçişten önce üç kullanıcısı olan bir veritabanında geçişten sonra ilk oluşturulan aktif kullanıcı
  Süper Admin'dir (ilk oluşturulan kullanıcı pasifse ondan sonraki aktif kullanıcı); öteki ikisi "Tam yetki" rolündedir ve her biri geçişten önce yapabildiği her panel isteğini yine
  yapabilir. (R-4)
- [x] AC-2 — Boş bir veritabanında açılışta oluşturulan ilk yönetici Süper Admin'dir. Kullanıcılar ekranından
  eklenen yeni kullanıcı "Tam yetki" rolündedir. (R-5)
- [x] AC-3 — Her panel endpoint'i için: ilgili yetkiyi taşıyan rolle istek başarılı olur, taşımayan rolle 403 döner.
  403 yanıtının başlığı "Bu işlem için yetkiniz yok." olur, iç ayrıntı ve yetki adı içermez, işlem yapılmaz
  (veritabanında değişiklik yok). (R-1, R-6)
- [x] AC-4 — Yalnızca Görüntüle yetkisi olan rol okuma isteklerinde başarılı olur, aynı ekranın değiştiren
  isteklerinde 403 alır. Yalnızca Yönet yetkisi olan rol aynı ekranın okuma isteklerinde de başarılı olur. (R-1, R-6)
- [x] AC-5 — Hiçbir yetkisi olmayan rol bütün panel endpoint'lerinde 403 alır; yalnızca kendi bilgisini okuma ve
  kendi şifresini değiştirme başarılı olur. Giriş yapmamış istek 401 alır. Log kabulü ve `/health` değişmez. (R-6)
- [x] AC-6 — Bir yetkiye bağlı olmayan ve "yalnızca giriş" olarak işaretlenmemiş bir panel endpoint'i olduğunda
  otomatik test başarısız olur. (R-7)
- [x] AC-7 — Bir rolün yetkisi kaldırılınca ya da kullanıcının rolü değiştirilince, aynı oturumla yapılan bir
  sonraki istek yeni yetkiye göre değerlendirilir (öncesi 200, sonrası 403 ve tersi). (R-8)
- [x] AC-8 — Kendi bilgisini okuyan kullanıcı rol adını, Süper Admin olup olmadığını ve yetki kodlarını alır. Süper
  Admin için liste yetki listesinin tamamıdır; "Tam yetki" ve özel roller için yalnızca seçili yetkilerdir. (R-9)
- [x] AC-9 — Kullanıcılar: Yönet yetkisi olan Süper Admin olmayan bir kullanıcı bir Süper Admin'i pasifleştirmeye
  ya da etkinleştirmeye çalışınca 403 alır ve kullanıcı değişmez. Son aktif Süper Admin'i pasifleştirme isteği
  sebebini söyleyen bir hatayla reddedilir. Başka bir aktif Süper Admin varken pasifleştirme başarılıdır. (R-10)
- [x] AC-10 — Mevcut panel ve e2e testlerinin davranış iddiaları değişmeden geçer (test kullanıcıları uygun rolle
  çalışır). (R-4)

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 2 |
| Review findings: real / noise | 8 / 2. R1 real: F-1 (güvenlik: grup dışı endpoint API anahtarıyla açılabiliyordu), F-2, F-3, F-4, N-1, N-2, N-3; R1 noise: N-4, N-5. R2 real: F-1 (ADR düzenleme kuralı). R3: temiz. |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |

## VERIFY ve ship kararları (harun.ozdek, 2026-12-04)
Ayrıntılı triage kayıtları için plana bakın: `specs/plans/0022-plan.md`, "Review 1/2 triage" ve "Review 3" bölümleri.
Kriter ↔ test haritası planın "Criterion ↔ test map" bölümündedir.

- **Kanıt:** HEAD f0181d3'te tam check `CHECK GREEN (full, 9 steps, 1207 s)`: birim 342 (Architecture 6, Domain 153,
  Application 158, Api 25), entegrasyon 294, e2e 138; başarısız ve atlanan test yok. Haritadaki bütün testler bu
  derlemede var (`AC3_AC4_*` Theory'si 16 uç). Sonraki commit yalnızca spec belgesini değiştirir.
- **Kapsam:** 18 panel ucunun 16'sı bir yetkiye bağlı ve hepsi `AC3_AC4_*` Theory'sinde sınanıyor. `/api/me` ve
  `/api/me/password` "yalnızca giriş" ister ve AC-5 testinde sınanıyor.
- **AC-10:** Mevcut testlerde assert değişmedi; yalnızca imza uyumu ve D-3 kurulumu değişti.
- **Bozma kontrolü:** VERIFY'da çalıştırılamadı. Testlerin kural bozulunca düşeceği assert'ler okunarak
  değerlendirildi: durum kodu, sabit başlık, veritabanı içerik özeti ve rol kimlikleri. BUILD'deki bozma kontrolü
  (D-7) üreticinin kendi kontrolüdür.
- **G-1 (kabul, kanıt sınırı):** AC-9'daki "son aktif Süper Admin" isteğinin HTTP 409 yanıtı ve sebep metni
  (`AuthEndpoints.cs`, `SetActiveAsync`) hiçbir testte sınanmıyor. Kural ve sebep metni handler düzeyinde kanıtlı
  (`RolHandlerTestleri.Son_aktif_super_admin_*` ve `YetkiTestleri.AC9_Iki_super_admin_*`). Durum API üzerinden sırayla
  tetiklenemiyor (D-6). HTTP üzerinden kurulacak bir yarış testi kararsız olurdu.
- **Notlar:** AC-1'in "erişim değişmedi" kanıtı iki testin birleşimidir (review 1 N-4). AC-3 testi yanıtta yetki
  kodunun geçmediğini sınar; 403 gövdesi yalnızca sabit durum ve başlıktan oluşur.
- **İzlenecekler (Spec 0023 ve sonrası):**
  - **0023 kısıtı (review 1 F-2):** Kullanıcılar: Yönet yetkisi olan dar bir rol kendine tam yetkili bir hesap
    açabilir. Yeni kullanıcının varsayılan rolü yetkisiz olmalı ya da rolü yalnızca Süper Admin seçebilmelidir.
  - Panelde yetkiye göre gösterme ve gizleme (0024).
