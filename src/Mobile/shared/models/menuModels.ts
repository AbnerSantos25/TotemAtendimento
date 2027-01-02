export interface MenuQueue {
  title : string;
  icon : string;
  color?: string;
  queueId: string;
  preferential: boolean;
}

export interface QueueRequest {
  queueId: string;
  preferential: boolean;
}