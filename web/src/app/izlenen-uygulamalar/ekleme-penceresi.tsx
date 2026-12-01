"use client";

import { useActionState, useEffect, useEffectEvent, useRef, useState } from "react";
import { uygulamaEkleAction, type EklemeState } from "./actions";

const inputClass = "mt-1 w-full rounded border border-zinc-400 bg-white px-2 py-1.5 dark:border-zinc-600 dark:bg-zinc-900";
const ikincil = "rounded border border-zinc-300 px-4 py-2 text-sm hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800";

const fields = [
  { name: "serviceName", label: "ServiceName", hint: "Log kayıtlarındaki ServiceName ile aynı yazılır." },
  { name: "healthUrl", label: "Sağlık adresi", hint: "http:// ya da https:// ile başlayan tam adres." },
] as const;

/**
 * "İzlenen uygulamalar" ekranının başlık satırındaki + düğmesi ve açtığı "Uygulama ekle" penceresi (Spec 0016, CB-2–CB-5).
 * Panelde tek ekleme yolu budur. Pencere native `<dialog>` + `showModal()`: açıkken arka plan etkisizdir ve ekran
 * okuyucudan gizlenir, Esc kapatır, dışarı tıklamak kapatmaz (plan 0016 risk 1). Bütün kapanışlar `close` olayından geçer:
 * içerik kaldırılır (girilenler atılır) ve odak + düğmesine döner. Başarı mesajı başlık satırında, +
 * düğmesinin solundadır; süreyle kaybolmaz, pencere yeniden açılınca kalkar (E-1). Bileşen liste ve yoklamanın dışında
 * durduğundan 10 sn'lik güncelleme açık pencereye dokunmaz (E-3).
 */
export function EklemePenceresi() {
  const pencereRef = useRef<HTMLDialogElement>(null);
  const artiRef = useRef<HTMLButtonElement>(null);
  const [acik, setAcik] = useState(false);
  const [mesaj, setMesaj] = useState("");
  const [kaydediliyor, setKaydediliyor] = useState(false);
  // Her açılışın numarası: bir gönderimin sonucu yalnızca kendi açılışına uygulanır (review 2 N-2).
  const [acilisNo, setAcilisNo] = useState(0);
  const sonAcilis = useRef(0);
  useEffect(() => {
    sonAcilis.current = acilisNo;
  }, [acilisNo]);

  // Pencerenin içeriği yalnızca açıkken çizilir: kapalıyken ekranda (gizli de olsa) form ya da alan yoktur (CB-2) ve
  // her açılış boş bir formla başlar (CB-3). İçerik çizildikten sonra pencere modal açılır, odak ServiceName'e gider.
  useEffect(() => {
    const pencere = pencereRef.current;
    if (!acik || !pencere || pencere.open) return;
    pencere.showModal();
    pencere.querySelector<HTMLInputElement>("#ekle-serviceName")?.focus();
  }, [acik]);

  function ac() {
    setMesaj("");
    setAcilisNo((n) => n + 1);
    setAcik(true);
  }

  function kapat() {
    pencereRef.current?.close();
  }

  function kapandi() {
    setAcik(false);
    setKaydediliyor(false);
    artiRef.current?.focus();
  }

  /**
   * Tab pencerenin dışına çıkmaz (CB-5): native modal arka planı etkisiz yapar ama son öğeden sonra odak tarayıcı arayüzüne
   * geçer. Son öğeden Tab ilkine, ilkinden Shift+Tab sonuncusuna döner.
   */
  function tabDongusu(e: React.KeyboardEvent<HTMLDialogElement>) {
    if (e.key !== "Tab") return;
    const odaklanabilir = [...e.currentTarget.querySelectorAll<HTMLElement>("button, input")].filter((el) => !el.hasAttribute("disabled"));
    if (odaklanabilir.length === 0) return;
    const ilk = odaklanabilir[0];
    const son = odaklanabilir[odaklanabilir.length - 1];
    if (!e.shiftKey && document.activeElement === son) {
      e.preventDefault();
      ilk.focus();
    } else if (e.shiftKey && document.activeElement === ilk) {
      e.preventDefault();
      son.focus();
    }
  }

  /**
   * Başarı bildirimi pencere içeriğinden bağımsızdır: içerik kapanınca kalksa da gönderim sürer ve sonucu buraya gelir;
   * pencere bir şekilde kapanmışsa da mesaj görünür (review 1 F-1). Gönderim sürerken pencere zorla kapanıp yeniden
   * açıldıysa eski gönderimin sonucu yeni pencereyi kapatmaz ve girilenleri silmez; yeni pencere açıkken mesaj da
   * gösterilmez (E-1, E-3; review 2 N-2).
   */
  function kaydedildi(ad: string, gonderimAcilisi: number) {
    if (gonderimAcilisi !== sonAcilis.current && pencereRef.current?.open) return;
    setMesaj(`${ad} izlemeye alındı.`);
    kapat();
  }

  /** Kayıt sürerken Esc pencereyi kapatmaz (review 1 F-1). */
  function iptalEdilince(e: React.SyntheticEvent<HTMLDialogElement>) {
    if (kaydediliyor) e.preventDefault();
  }

  return (
    // Bileşenin öğeleri başlık satırının öğeleridir (`contents`): geniş ekranda mesaj + düğmesinin solunda; dar ekranda
    // (md altı) başlık ile + düğmesi ilk satırda kalır, mesaj başlık satırının içinde alt satıra iner ki başlık sıkışmasın
    // (review 1 F-2).
    <div className="contents">
      <p aria-live="polite" className="order-last min-w-0 basis-full text-sm break-words text-green-800 md:order-none md:flex-1 md:basis-0 md:text-right dark:text-green-300">
        {mesaj && <span>{mesaj}</span>}
      </p>
      <button
        ref={artiRef}
        type="button"
        onClick={ac}
        aria-label="Uygulama ekle"
        title="Uygulama ekle"
        className="inline-flex h-10 w-10 shrink-0 items-center justify-center rounded border border-zinc-300 hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800"
      >
        <svg aria-hidden="true" viewBox="0 0 24 24" className="h-5 w-5" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round">
          <path d="M12 5v14M5 12h14" />
        </svg>
      </button>
      <dialog
        ref={pencereRef}
        aria-labelledby="ekle-baslik"
        onClose={kapandi}
        onCancel={iptalEdilince}
        onKeyDown={tabDongusu}
        className="m-auto w-[min(32rem,calc(100vw-2rem))] rounded border border-zinc-300 bg-white p-4 text-zinc-900 backdrop:bg-black/50 dark:border-zinc-700 dark:bg-zinc-900 dark:text-zinc-100"
      >
        {acik && (
          <>
            <div className="mb-4 flex items-center justify-between gap-2">
              <h2 id="ekle-baslik" className="text-lg font-semibold">Uygulama ekle</h2>
              <button type="button" onClick={kapat} disabled={kaydediliyor} aria-label="Kapat" className="h-10 w-10 shrink-0 rounded text-xl hover:bg-zinc-100 disabled:opacity-60 dark:hover:bg-zinc-800">
                <span aria-hidden="true">×</span>
              </button>
            </div>
            <EklemeFormu acilisNo={acilisNo} onKaydedildi={kaydedildi} onVazgec={kapat} onKaydediliyor={setKaydediliyor} />
          </>
        )}
      </dialog>
    </div>
  );
}

/**
 * Penceredeki form (Spec 0016, CB-4, CB-5). Her açılışta yeniden kurulur. Reddedilen kayıtta değerler alanlarda kalır
 * (`key` + `defaultValue`; plan 0016 risk 5), odak ilk hatalı alana, alan hatası yoksa ServiceName'e gider; genel mesaj
 * her sonuçta yeniden kurulur ki aynı mesaj yeniden duyurulsun. Başarı, gönderimin kendisinde üst bileşene bildirilir:
 * içerik kalksa da bildirim kaybolmaz (review 1 F-1). Kayıt sürerken "Vazgeç" devre dışıdır ve durum üst bileşene
 * bildirilir (× ve Esc için).
 */
function EklemeFormu({
  acilisNo,
  onKaydedildi,
  onVazgec,
  onKaydediliyor,
}: {
  acilisNo: number;
  onKaydedildi: (ad: string, gonderimAcilisi: number) => void;
  onVazgec: () => void;
  onKaydediliyor: (kaydediliyor: boolean) => void;
}) {
  const [state, action, pending] = useActionState<EklemeState, FormData>(async (onceki, form) => {
    const sonuc = await uygulamaEkleAction(onceki, form);
    if (sonuc.saved) onKaydedildi(sonuc.saved, acilisNo);
    return sonuc;
  }, { deneme: 0 });
  const formRef = useRef<HTMLFormElement>(null);
  const durumBildir = useEffectEvent(onKaydediliyor);

  useEffect(() => {
    durumBildir(pending);
  }, [pending]);

  useEffect(() => {
    if (state.deneme === 0 || state.saved) return;
    const form = formRef.current;
    const hedef = form?.querySelector<HTMLInputElement>("input[aria-invalid=true]") ?? form?.querySelector<HTMLInputElement>("#ekle-serviceName");
    hedef?.focus();
  }, [state]);

  return (
    <form ref={formRef} action={action} aria-label="Uygulama ekle" className="grid gap-4">
      {fields.map((field) => {
        const id = `ekle-${field.name}`;
        const error = state.errors?.[field.name]?.[0];
        return (
          <div key={field.name} className="min-w-0">
            <label htmlFor={id} className="block text-sm font-medium">{field.label}</label>
            <input
              key={`${field.name}-${state.deneme}`}
              id={id}
              name={field.name}
              type="text"
              autoComplete="off"
              required
              defaultValue={state.values?.[field.name] ?? ""}
              aria-invalid={error ? true : undefined}
              aria-describedby={[`${id}-ipucu`, error ? `${id}-hata` : null].filter(Boolean).join(" ")}
              className={inputClass}
            />
            <p id={`${id}-ipucu`} className="mt-1 text-xs text-zinc-600 dark:text-zinc-400">{field.hint}</p>
            {error && <p id={`${id}-hata`} className="mt-1 text-sm text-red-700 dark:text-red-300">{error}</p>}
          </div>
        );
      })}
      <div aria-live="polite">
        {state.message && <p key={state.deneme} role="alert" className="text-sm text-red-700 dark:text-red-300">{state.message}</p>}
      </div>
      <div className="flex flex-wrap justify-end gap-2">
        <button type="button" onClick={onVazgec} disabled={pending} className={`${ikincil} disabled:opacity-60`}>Vazgeç</button>
        <button type="submit" disabled={pending} className="rounded bg-blue-700 px-4 py-2 text-sm text-white hover:bg-blue-800 disabled:opacity-60">
          {pending ? "Kaydediliyor…" : "Kaydet"}
        </button>
      </div>
    </form>
  );
}
