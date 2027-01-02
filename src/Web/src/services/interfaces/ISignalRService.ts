export interface PasswordCalledPayload {
  code: number;
  patientName: string;
}

export interface PasswordServedPayload {
  code: number;
}

export interface NewPasswordAssignedPayload {
  code: number;
  createdAt: string;
}

export interface PasswordCreatedPayload {
  code: number;
  createdAt: string;
  preferential: boolean;
}

export interface QueuePasswordUpdatedPayload {
  code: number;
  preferential: boolean;
  serviceLocationId: string;
  serviceLocationName: string;
  served: boolean;
}

export interface PanelPasswordCalledPayload {
  passwordCode: string;
  serviceLocationName: string;
  serviceLocationNumber?: number | null;
}

export interface ISignalRService {
  startAsync(serviceLocationId: string): Promise<void>;
  stopAsync(): Promise<void>;
  joinQueueAsync(queueId: string): Promise<void>;
  joinQueuesAsync(queueIds: string[]): Promise<void>;
  leaveQueueAsync(queueId: string): Promise<void>;

  onPasswordCalled(callback: (data: PasswordCalledPayload) => void): void;
  onPasswordRecalled(callback: (data: PasswordCalledPayload) => void): void;
  onPasswordServed(callback: (data: PasswordServedPayload) => void): void;
  onNewPasswordAssigned(callback: (data: NewPasswordAssignedPayload) => void): void;
  onPasswordCreated(callback: (data: PasswordCreatedPayload) => void): void;
  onQueuePasswordUpdated(callback: (data: QueuePasswordUpdatedPayload) => void): void;
  onPanelPasswordCalled(callback: (data: PanelPasswordCalledPayload) => void): void;

  offAll(): void;
  isConnected(): boolean;
  /** Avisa quando a conexão cai, reconecta ou fecha. Retorna a função para cancelar a inscrição. */
  onConnectionStateChange(listener: (connected: boolean) => void): () => void;
}
