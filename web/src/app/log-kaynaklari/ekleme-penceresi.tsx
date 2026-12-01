"use client";

import { useActionState, useEffect, useEffectEvent, useRef } from "react";
import type { IssuedLogSourceKey } from "@/lib/api-client";
import { kaynakEkleAction, type EklemeState } from "./actions";

const inputClass = "mt-1 w-full rounded border border-zinc-400 bg-white px-2 py-1.5 dark:border-zinc-600 dark:bg-zinc-900";
const ikincil = "rounded border border-zinc-300 px-4 py-2 text-sm hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800";
const ALAN = "kaynak-serviceName";

/**
 * "Log kaynağı ekle" penceresinin formu (Spec 0017, AC-2, AC-3). Tek alan ServiceName. Reddedilen kayıtta değer alanda
 * kalır, odak alana gider ve hata alana bağlanıp duyurulur. Başarıda anahtar üst bileşene verilir; pencere anahtar
 * görünümüne geçer. Kayıt sürerken "Vazgeç" devre dışıdır ve durum üst bileşene bildirilir (× ve Esc için).
 */
export function EklemeFormu({
  onAnahtar,
  onVazgec,
  onIsleniyor,
}: {
  onAnahtar: (issued: IssuedLogSourceKey) => void;
  onVazgec: () => void;
  onIsleniyor: (isleniyor: boolean) => void;
}) {
  const [state, action, pending] = useActionState<EklemeState, FormData>(async (onceki, form) => {
    const sonuc = await kaynakEkleAction(onceki, form);
    if (sonuc.issued) onAnahtar(sonuc.issued);
    // Ham anahtar formun durumunda kalmaz.
    return { ...sonuc, issued: undefined };
  }, { deneme: 0 });
  const alanRef = useRef<HTMLInputElement>(null);
  const durumBildir = useEffectEvent(onIsleniyor);

  useEffect(() => {
    durumBildir(pending);
  }, [pending]);

  useEffect(() => {
    if (state.deneme > 0) alanRef.current?.focus();
  }, [state]);

  const error = state.errors?.serviceName?.[0];

  return (
    <form action={action} aria-label="Log kaynağı ekle" className="grid gap-4">
      <div className="min-w-0">
        <label htmlFor={ALAN} className="block text-sm font-medium">ServiceName</label>
        <input
          ref={alanRef}
          key={`serviceName-${state.deneme}`}
          id={ALAN}
          name="serviceName"
          type="text"
          autoComplete="off"
          required
          defaultValue={state.value ?? ""}
          aria-invalid={error ? true : undefined}
          aria-describedby={[`${ALAN}-ipucu`, error ? `${ALAN}-hata` : null].filter(Boolean).join(" ")}
          className={inputClass}
        />
        <p id={`${ALAN}-ipucu`} className="mt-1 text-xs text-zinc-600 dark:text-zinc-400">Logları gönderecek uygulamanın adı; log kayıtlarında bu adla görünür.</p>
        {error && <p id={`${ALAN}-hata`} className="mt-1 text-sm text-red-700 dark:text-red-300">{error}</p>}
      </div>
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
