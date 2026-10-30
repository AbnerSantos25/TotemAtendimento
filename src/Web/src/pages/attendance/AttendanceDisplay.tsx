import { GetLocalized } from "@/shared/localization/i18n";
import { Labels, Messages } from "@/shared/localization/keys";
import { AGShowMessage } from "@/components/AGShowMessage";
import { Button } from "@/components/ui/button";
import {
    Dialog,
    DialogContent,
    DialogDescription,
    DialogHeader,
    DialogTitle,
} from "@/components/ui/dialog";
import { useAuth } from "@/hooks/useAuth";
import { useOrganizationSettings } from "@/hooks/useOrganizationSettings";
import { formatCnpj } from "@/lib/formatters";
import type { AttendanceDisplayView } from "@/models/PasswordModels";
import type { PanelPasswordCalledPayload } from "@/services/interfaces/ISignalRService";
import { passwordService } from "@/services/PasswordService";
import { queueService } from "@/services/QueueService";
import { signalRService } from "@/services/SignalRService";
import { Loader2, LogOut, Monitor, Settings, ShieldPlus } from "lucide-react";
import { useCallback, useEffect, useState } from "react";

// Número cadastrado do guichê; sem número, o painel mostra "-" em vez de inventar um.
const deskNumber = (call: AttendanceDisplayView) => call.serviceLocationNumber?.toString() ?? "-";

export function AttendanceDisplay() {
    const [passwords, setPasswords] = useState<AttendanceDisplayView[]>([]);
    const [loading, setLoading] = useState(true);
    const [openSettings, setOpenSettings] = useState(false);
    const [isConnected, setIsConnected] = useState(false);
    const { signOut } = useAuth();
    const { settings: organization } = useOrganizationSettings();

    // O painel roda em TV e tablet: o rem passa a acompanhar a menor dimensao da tela,
    // entao todo o layout escala junto. 1.48vmin = 16px em 1080p.
    useEffect(() => {
        const root = document.documentElement;
        root.style.fontSize = "max(12px, 1.48vmin)";
        return () => {
            root.style.fontSize = "";
        };
    }, []);

    const fetchLatestCalls = useCallback(async () => {
        try {
            const result = await passwordService.getLatestCallsAsync();
            if (result.success) {
                setPasswords(result.data);
            } else {
                AGShowMessage.error({
                    title: GetLocalized(Labels.Error),
                    description: GetLocalized(Messages.FailedToLoadPasswords),
                });
            }
        } catch (error) {
            console.error("Failed to fetch latest calls", error);
        } finally {
            setLoading(false);
        }
    }, []);

    useEffect(() => {
        let mounted = true;
        fetchLatestCalls();

        const setupSignalR = async () => {
            try {
                await signalRService.startAsync("panel-global-temp");

                const queueResult = await queueService.getAllQueuesAsync();
                if (queueResult.success) {
                    const activeQueueIds = queueResult.data.filter(q => q.isActive).map(q => q.id);
                    await signalRService.joinQueuesAsync(activeQueueIds);
                } else {
                    console.error("[SignalR - Panel] Failed to fetch queues to join:", queueResult);
                }

                signalRService.onPanelPasswordCalled((data: PanelPasswordCalledPayload) => {
                    if (!mounted) {
                        return;
                    }

                    setPasswords((prev) => {
                        // O backend manda o código no mesmo formato do GET de últimas chamadas (ex.: N012).
                        const newPassword: AttendanceDisplayView = {
                            passwordCode: data.passwordCode,
                            serviceLocationName: data.serviceLocationName || "",
                            serviceLocationNumber: data.serviceLocationNumber,
                            index: 1
                        };

                        const updatedList = [newPassword, ...prev].slice(0, 6).map((p, idx) => ({
                            ...p,
                            index: idx + 1
                        }));

                        return updatedList;
                    });
                });
            } catch (e) {
                console.error("SignalR start failed in AttendanceDisplay", e);
            }
        };

        setupSignalR();

        const interval = setInterval(() => {
            setIsConnected(signalRService.isConnected());
        }, 1000);

        return () => {
            mounted = false;
            clearInterval(interval);
            signalRService.offAll();
            signalRService.stopAsync();
        };
    }, [fetchLatestCalls]);

    const handleLogout = async () => {
        await signOut();
    };

    if (loading) {
        return (
            <div className="fixed inset-0 flex items-center justify-center bg-[#051A2C] text-white">
                <Loader2 className="h-12 w-12 animate-spin text-[#6FC5FF]" />
            </div>
        );
    }

    const currentCall = passwords.length > 0 ? passwords[0] : null;
    const previousCalls = passwords.length > 1 ? passwords.slice(1) : [];

    return (
        <div className="fixed inset-0 bg-[#051A2C] text-white flex portrait:flex-col overflow-hidden font-sans">

            {/* Anuncia a senha chamada para leitores de tela; só fala quando o conteúdo muda (chamada nova) */}
            <div className="sr-only" aria-live="polite" aria-atomic="true">
                {currentCall && GetLocalized(Messages.PasswordCalledAnnouncement, {
                    code: currentCall.passwordCode,
                    desk: currentCall.serviceLocationNumber ?? currentCall.serviceLocationName,
                })}
            </div>

            {/* Hover Menu Top Right */}
            <div className="absolute top-0 right-0 p-4 opacity-0 hover:opacity-100 transition-opacity duration-300 flex gap-2 z-50 items-center">
                <div className={`px-3 py-1.5 rounded-md border text-sm font-medium flex items-center gap-2 ${isConnected
                    ? "border-green-500/30 bg-green-500/10 text-green-400"
                    : "border-red-500/30 bg-red-500/10 text-red-400"
                    }`}>
                    <span className="relative flex h-2.5 w-2.5">
                        {isConnected ? (
                            <>
                                <span className="absolute inline-flex h-full w-full animate-ping rounded-full bg-green-400 opacity-75"></span>
                                <span className="relative inline-flex h-2.5 w-2.5 rounded-full bg-green-500"></span>
                            </>
                        ) : (
                            <span className="relative inline-flex h-2.5 w-2.5 rounded-full bg-red-500"></span>
                        )}
                    </span>
                    {isConnected ? GetLocalized(Labels.SignalRActive) : GetLocalized(Labels.Disconnected)}
                </div>
                <Button variant="secondary" onClick={() => setOpenSettings(true)}>
                    <Settings className="mr-2 h-4 w-4" />
                    {GetLocalized(Labels.Queues)}
                </Button>
                <Button variant="destructive" onClick={handleLogout}>
                    <LogOut className="mr-2 h-4 w-4" />
                    {GetLocalized(Labels.Logout)}
                </Button>
            </div>

            {/* Left Column - History */}
            <div className="w-[36rem] portrait:w-full portrait:order-last bg-white border-r portrait:border-r-0 border-[#E6E6E6] flex flex-col z-10">
                {/* Header da Coluna (Logo) */}
                <div className="py-8 px-8 flex flex-col items-center justify-center">
                    {organization?.logoUrl ? (
                        <img src={organization.logoUrl} alt={organization.name} className="h-20 max-w-full object-contain mb-2" />
                    ) : (
                        <ShieldPlus className="h-14 w-14 text-[#003A6D] mb-2" strokeWidth={1.5} />
                    )}
                    <h2 className="text-xl font-bold text-[#003A6D] text-center leading-tight uppercase break-words max-w-full">
                        {organization?.name}
                    </h2>
                </div>

                {/* Título "Últimas Senhas" com linhas decorativas */}
                <div className="flex items-center justify-center mb-4 px-8">
                    <div className="h-px bg-[#E6E6E6] flex-1"></div>
                    <h3 className="mx-4 text-[#003A6D] font-normal text-4xl tracking-wide uppercase">{GetLocalized(Labels.LatestPasswords)}</h3>
                    <div className="h-px bg-[#E6E6E6] flex-1"></div>
                </div>

                {/* Lista de Senhas Anteriores */}
                <div className="flex-1 overflow-hidden flex flex-col px-8 pb-8 gap-4">
                    {previousCalls.map((call, idx) => (
                        <div key={idx} className="flex flex-col border-b border-[#E6E6E6] pb-3">
                            <div className="flex justify-between mb-1">
                                <span className="bg-[#003A6D] text-white text-2xl font-bold px-3 py-1 rounded-full uppercase tracking-wider">
                                    {GetLocalized(Labels.Password)}
                                </span>
                                <span className="bg-[#003A6D] text-white text-2xl font-bold px-3 py-1 rounded-full uppercase tracking-wider">
                                    {GetLocalized(Labels.Desk)}
                                </span>
                            </div>
                            <div className="flex justify-between items-baseline px-2">
                                <span className="text-6xl font-bold text-[#003A6D]">
                                    {call.passwordCode}
                                </span>
                                <span className="text-6xl font-bold text-[#0A6DB5]">
                                    {deskNumber(call)}
                                </span>
                            </div>
                        </div>
                    ))}

                    {/* Fill empty spaces mantendo o layout */}
                    {Array.from({ length: Math.max(0, 5 - previousCalls.length) }).map((_, idx) => (
                        <div key={`empty-${idx}`} className="flex flex-col border-b border-[#E6E6E6] pb-3 opacity-30">
                            <div className="flex justify-between mb-1">
                                <span className="bg-[#003A6D] text-white text-2xl font-bold px-3 py-1 rounded-full uppercase tracking-wider">
                                    {GetLocalized(Labels.Password)}
                                </span>
                                <span className="bg-[#003A6D] text-white text-2xl font-bold px-3 py-1 rounded-full uppercase tracking-wider">
                                    {GetLocalized(Labels.Desk)}
                                </span>
                            </div>
                            <div className="flex justify-between items-baseline px-2">
                                <span className="text-6xl font-bold text-[#003A6D]">----</span>
                                <span className="text-6xl font-bold text-[#0A6DB5]">-</span>
                            </div>
                        </div>
                    ))}
                </div>
            </div>

            {/* Main Column */}
            <div className="flex-1 flex flex-col bg-[#051A2C]">

                {/* Header - Senha Atual */}
                <div className="h-[15.625rem] shrink-0 bg-[#003A6D] flex">
                    {/* Área Código */}
                    <div className="flex-1 flex flex-col items-start mx-20 justify-center">
                        <div className="bg-white text-[#003A6D] font-bold text-3xl py-1 px-8 rounded-xl mb-2 uppercase tracking-widest">
                            {GetLocalized(Labels.Password)}
                        </div>
                        <div className="text-9xl font-bold leading-none tracking-tighter text-[#6FC5FF]">
                            {currentCall ? currentCall.passwordCode : "----"}
                        </div>
                    </div>

                    {/* Área Guichê */}
                    <div className="w-1/3 flex flex-col items-start justify-center bg-[#003A6D]">
                        <div className="bg-white text-[#003A6D] font-bold text-3xl py-1 px-8 rounded-xl mb-2 uppercase tracking-widest">
                            {GetLocalized(Labels.Desk)}
                        </div>
                        <div className="text-9xl font-bold leading-none text-[#6FC5FF]">
                            {currentCall ? deskNumber(currentCall) : "-"}
                        </div>
                    </div>
                </div>

                {/* Content - Informações do Exame */}
                <div className="relative flex-1 flex items-center justify-center px-16 overflow-hidden">
                    <img src="/attendance-bg.png" alt="" aria-hidden="true" className="absolute inset-0 w-full h-full object-cover opacity-30" />
                    <div className="absolute inset-0 bg-[#051A2C]/40"></div>
                    {currentCall ? (
                        <div className="relative z-10 flex w-full h-full items-center justify-between gap-12">
                            <div className="flex-1 max-w-2xl">
                                <h1 className="text-8xl font-bold text-[#6FC5FF] mb-6 uppercase leading-[1.1] break-words">
                                    {currentCall.serviceLocationName}
                                </h1>
                                <p className="text-3xl text-white leading-snug">
                                    {GetLocalized(Messages.PleaseProceedTo)} {currentCall.serviceLocationName}
                                    {currentCall.serviceLocationNumber != null && ` — ${GetLocalized(Labels.Workstation)} ${currentCall.serviceLocationNumber}`}
                                    , {GetLocalized(Messages.ToBeServed)}
                                </p>
                            </div>
                        </div>
                    ) : (
                        <div className="relative z-10 text-center opacity-50">
                            <Monitor className="h-32 w-32 mx-auto mb-6 text-[#6FC5FF]" />
                            <p className="text-4xl font-bold text-[#6FC5FF]">{GetLocalized(Messages.WaitingForCalls)}</p>
                        </div>
                    )}
                </div>

                {/* Footer */}
                <div className="h-[3.75rem] shrink-0 bg-white flex items-center justify-center gap-6 z-10">
                    <span className="text-xl font-bold text-[#003A6D] tracking-wide">{organization?.websiteUrl}</span>
                    {organization?.cnpj && (
                        <span className="text-base font-medium text-[#003A6D]/70">CNPJ {formatCnpj(organization.cnpj)}</span>
                    )}
                </div>
            </div>

            {/* Settings Dialog */}
            <Dialog open={openSettings} onOpenChange={setOpenSettings}>
                <DialogContent className="sm:max-w-[425px]">
                    <DialogHeader>
                        <DialogTitle>{GetLocalized(Labels.FilterQueues)}</DialogTitle>
                        <DialogDescription>
                            {GetLocalized(Messages.SelectQueuesToDisplay)}
                            {GetLocalized(Messages.SaveFeatureNotImplemented)}
                        </DialogDescription>
                    </DialogHeader>
                    <div className="py-6">
                        <p className="text-sm text-gray-500 text-center">
                            {GetLocalized(Messages.CheckboxListWillAppearHere)}
                        </p>
                    </div>
                </DialogContent>
            </Dialog>
        </div>
    );
}