"use client";

import { useRef, useState } from "react";
import { ModalPencere, PencereBasligi } from "@/components/modal-pencere";
import type { IssuedLogSourceKey, LogSource } from "@/lib/api-client";
import { LocalMinute, LocalTime } from "@/lib/format-time";
import type { AnahtarIslemi } from "./actions";
import { AnahtarGosterimi } from "./anahtar-gosterimi";
import { EklemeFormu } from "./ekleme-penceresi";
import { OnayIcerigi } from "./onay-penceresi";

const ikincil = "rounded border border-zinc-300 px-3 py-1 text-sm hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800";

/** Penceredeki görünüm: ekleme formu, onay ya da bir kez gösterilen anahtar. `no`: görünümün ait olduğu açılış. */
type Gorunum = { no: number } & (
  | { tur: "ekle" }
  | { tur: "onay"; islem: AnahtarIslemi; kaynak: LogSource }
  | { tur: "anahtar"; issued: IssuedLogSourceKey }
);

type YeniGorunum = { tur: "ekle" } | { tur: "onay"; islem: AnahtarIslemi; kaynak: LogSource };

const BASLIK = "pencere-baslik";

const ilkOdak: Record<Gorunum["tur"], string> = {
  ekle: "#kaynak-serviceName",
  onay: "#onay-vazgec",
  anahtar: "#anahtar-degeri",
};

const basliklar: Record<Gorunum["tur"] | AnahtarIslemi, string> = {
  ekle: "Log kaynağı ekle",
  onay: "",
  yenile: "Anahtarı yenile",
  iptal: "Anahtarı iptal et",
  anahtar: "Yeni API anahtarı",
};

/**
 * "Log kaynakları" ekranının gövdesi (Spec 0017, User experience): başlık satırı (+ düğmesi), liste ve tek modal pencere.
 * Pencere üç görünümden birini taşır; ekleme ve yenileme başarılı olunca aynı pencere anahtar görünümüne geçer. Ham
 * anahtar yalnızca bu görünümün durumundadır; pencere kapanınca atılır (R-2; plan 0017 risk 4). Kapanınca odak açan
 * düğmeye, o yoksa aynı satırın öteki düğmesine, satır da yoksa + düğmesine döner (Accessibility).
 */
export function KaynakListesi({ kaynaklar }: { kaynaklar: LogSource[] }) {
  const pencereRef = useRef<HTMLDialogElement>(null);
  const artiRef = useRef<HTMLButtonElement>(null);
  const [gorunum, setGorunum] = useState<Gorunum | null>(null);
  const [isleniyor, setIsleniyor] = useState(false);
  const [mesaj, setMesaj] = useState("");
  /** Pencereyi açan düğmenin kimliği ve satırı (odak dönüşü). */
  const acan = useRef<{ dugme: string; satir?: string } | null>(null);
  /** Son açılışın numarası: bir işlemin sonucu yalnızca kendi açılışına uygulanır (0016 deseni; 0017 review 1 F-2). */
  const sonAcilis = useRef(0);

  function ac(yeni: YeniGorunum, dugme: string, satir?: string) {
    setMesaj("");
    acan.current = { dugme, satir };
    sonAcilis.current += 1;
    setGorunum({ ...yeni, no: sonAcilis.current });
  }

  function kapat() {
    pencereRef.current?.close();
  }

  function kapandi() {
    setGorunum(null);
    setIsleniyor(false);
    const hedef = acan.current;
    acan.current = null;
    const geri =
      (hedef && document.getElementById(hedef.dugme)) ??
      (hedef?.satir ? document.querySelector<HTMLElement>(`[data-kaynak="${CSS.escape(hedef.satir)}"] button`) : null) ??
      artiRef.current;
    geri?.focus();
  }

  /**
   * İşlem bitti, aynı pencere anahtar görünümüne geçer; form kalktığı için "işleniyor" burada kapanır. Anahtar bir kez
   * üretilir ve geri getirilemez: pencere bu arada zorla kapanmış ya da başka bir iş için açılmışsa da gösterilir
   * (kapalıysa yeniden açılır; kapanınca odak, yenilemede o satırın "Anahtarı yenile" düğmesine, eklemede + düğmesine
   * döner; 0017 review 2 R2-3). Pencere o sırada başka bir açılışın anahtarını gösteriyorsa onun yerine geçer: iki yavaş
   * anahtar işleminin üst üste binip pencerenin zorla kapandığı bu durum kabul edilmiş risktir (review 2 R2-1; kaybolan
   * anahtar "Anahtarı yenile" ile yeniden üretilir).
   */
  function anahtarGoster(issued: IssuedLogSourceKey, no: number, satir?: string) {
    setIsleniyor(false);
    if (no !== sonAcilis.current || !pencereRef.current?.open) {
      if (!pencereRef.current?.open) acan.current = satir ? { dugme: `${satir}-yenile`, satir } : { dugme: "kaynak-ekle" };
      sonAcilis.current += 1;
      setGorunum({ tur: "anahtar", issued, no: sonAcilis.current });
      return;
    }
    setGorunum({ tur: "anahtar", issued, no });
  }

  /**
   * İptal tamamlandı. Sonuç kendi açılışına aitse mesaj yazılır ve pencere kapanır; pencere bu arada başka bir iş için
   * açıldıysa o pencereye dokunulmaz (satır, liste yenilenince "İptal edildi" gösterir).
   */
  function iptalEdildi(kaynak: LogSource, no: number) {
    if (no !== sonAcilis.current && pencereRef.current?.open) return;
    setMesaj(`${kaynak.serviceName} anahtarı iptal edildi.`);
    if (no !== sonAcilis.current) return;
    // "Anahtarı iptal et" düğmesi liste yenilenince kalkar; odak aynı satırın "Anahtarı yenile" düğmesine döner.
    acan.current = { dugme: `${kaynak.id}-yenile`, satir: kaynak.id };
    kapat();
  }

  const baslik = gorunum ? (gorunum.tur === "onay" ? basliklar[gorunum.islem] : basliklar[gorunum.tur]) : "";

  return (
    <>
      {/* Başlık satırı: başlık, durum mesajı ve + düğmesi (0016 düzeni). */}
      <div className="mb-4 flex flex-wrap items-center justify-between gap-x-3">
        <h1 className="text-xl font-semibold">Log kaynakları</h1>
        <p aria-live="polite" className="order-last min-w-0 basis-full text-sm break-words text-green-800 md:order-none md:flex-1 md:basis-0 md:text-right dark:text-green-300">
          {mesaj && <span>{mesaj}</span>}
        </p>
        <button
          ref={artiRef}
          type="button"
          onClick={() => ac({ tur: "ekle" }, "kaynak-ekle")}
          id="kaynak-ekle"
          aria-label="Log kaynağı ekle"
          title="Log kaynağı ekle"
          className="inline-flex h-10 w-10 shrink-0 items-center justify-center rounded border border-zinc-300 hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800"
        >
          <svg aria-hidden="true" viewBox="0 0 24 24" className="h-5 w-5" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round">
            <path d="M12 5v14M5 12h14" />
          </svg>
        </button>
      </div>

      {kaynaklar.length === 0 ? (
        <div role="status" className="rounded border border-dashed border-zinc-300 p-10 text-center dark:border-zinc-700">
          <p className="font-medium">Henüz log kaynağı yok</p>
        </div>
      ) : (
        <ul aria-label="Log kaynakları" className="grid gap-3">
          {kaynaklar.map((k) => (
            <li key={k.id} data-kaynak={k.id} className="min-w-0 rounded border border-zinc-200 p-3 dark:border-zinc-800">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <h2 className="min-w-0 font-mono text-base font-semibold break-all">{k.serviceName}</h2>
                <span
                  className={
                    k.hasActiveKey
                      ? "rounded bg-green-100 px-2 py-0.5 text-xs font-medium text-green-900 dark:bg-green-950 dark:text-green-200"
                      : "rounded bg-zinc-200 px-2 py-0.5 text-xs font-medium text-zinc-800 dark:bg-zinc-800 dark:text-zinc-200"
                  }
                >
                  {k.hasActiveKey ? "Aktif" : "İptal edildi"}
                </span>
              </div>
              <dl className="mt-2 grid gap-x-4 gap-y-1 text-sm sm:grid-cols-[auto_1fr]">
                <dt className="text-zinc-600 dark:text-zinc-400">Ekleyen</dt>
                <dd className="min-w-0 break-words">
                  {k.createdBy ?? "—"}, <LocalTime iso={k.createdAt} />
                </dd>
                <dt className="text-zinc-600 dark:text-zinc-400">{k.keyAction === "Generated" ? "Anahtarı son üreten" : "Anahtarı iptal eden"}</dt>
                <dd className="min-w-0 break-words">
                  {k.keyActionBy ?? "—"}, <LocalTime iso={k.keyActionAt} />
                </dd>
                {/* Spec 0018, R-2: anahtar yenilense ya da iptal edilse de korunur; en fazla 1 dk geriden gelir. */}
                <dt className="text-zinc-600 dark:text-zinc-400">Son log alınma</dt>
                <dd className="min-w-0 break-words">{k.lastLogReceivedAt ? <LocalMinute iso={k.lastLogReceivedAt} /> : "Henüz log gelmedi"}</dd>
              </dl>
              <div className="mt-3 flex flex-wrap gap-2">
                <button
                  id={`${k.id}-yenile`}
                  type="button"
                  onClick={() => ac({ tur: "onay", islem: "yenile", kaynak: k }, `${k.id}-yenile`, k.id)}
                  aria-label={`${k.serviceName}: Anahtarı yenile`}
                  className={ikincil}
                >
                  Anahtarı yenile
                </button>
                {k.hasActiveKey && (
                  <button
                    id={`${k.id}-iptal`}
                    type="button"
                    onClick={() => ac({ tur: "onay", islem: "iptal", kaynak: k }, `${k.id}-iptal`, k.id)}
                    aria-label={`${k.serviceName}: Anahtarı iptal et`}
                    className={ikincil}
                  >
                    Anahtarı iptal et
                  </button>
                )}
              </div>
            </li>
          ))}
        </ul>
      )}

      <ModalPencere pencereRef={pencereRef} acik={gorunum !== null} baslikId={BASLIK} ilkOdak={gorunum ? ilkOdak[gorunum.tur] : ""} kilitli={isleniyor} onKapandi={kapandi}>
        {gorunum && (
          <>
            <PencereBasligi id={BASLIK} baslik={baslik} onKapat={kapat} kapatKilitli={isleniyor} />
            {gorunum.tur === "ekle" && (
              <EklemeFormu onIsleniyor={setIsleniyor} onVazgec={kapat} onAnahtar={(issued) => anahtarGoster(issued, gorunum.no)} />
            )}
            {gorunum.tur === "onay" && (
              <OnayIcerigi
                islem={gorunum.islem}
                kaynak={gorunum.kaynak}
                onIsleniyor={setIsleniyor}
                onVazgec={kapat}
                onAnahtar={(issued) => anahtarGoster(issued, gorunum.no, gorunum.kaynak.id)}
                onIptalEdildi={() => iptalEdildi(gorunum.kaynak, gorunum.no)}
              />
            )}
            {gorunum.tur === "anahtar" && <AnahtarGosterimi issued={gorunum.issued} onKapat={kapat} />}
          </>
        )}
      </ModalPencere>
    </>
  );
}
