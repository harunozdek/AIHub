"use server";

import { revalidatePath } from "next/cache";
import { addMonitoredApp, type FieldErrors } from "@/lib/api-client";

const PAGE = "/uygulama-ekle";
const LISTE = "/izlenen-uygulamalar";

export type EklemeState = {
  /** Her gönderimde artar: form alanları sonuca göre yeniden kurulur (plan 0015 risk 2). */
  deneme: number;
  saved?: string;
  errors?: FieldErrors;
  message?: string;
  /** Reddedilen eklemede girilen değerler alanlara geri gelir (Spec 0015, E-2). */
  values?: { serviceName: string; healthUrl: string };
};

/**
 * Panelde tek ekleme yolu (Spec 0015, CB-2, CB-3; Supersedes 0014 CB-1). Kurallar backend'dedir (0005 R-1–R-3, AC-11):
 * alan hataları alan adlarıyla, aynı ServiceName ServiceName alanına, 200 sınırı genel mesaj olarak gelir.
 */
export async function uygulamaEkleAction(previous: EklemeState, form: FormData): Promise<EklemeState> {
  const values = {
    serviceName: String(form.get("serviceName") ?? ""),
    healthUrl: String(form.get("healthUrl") ?? ""),
  };
  const deneme = previous.deneme + 1;
  const result = await addMonitoredApp(values, PAGE);
  if (result.ok) {
    revalidatePath(LISTE);
    return { deneme, saved: values.serviceName.trim() };
  }
  if (result.kind === "validation") {
    return { deneme, values, errors: result.errors };
  }
  if (result.kind === "conflict") {
    return { deneme, values, message: result.message };
  }
  return { deneme, values, message: "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin." };
}
