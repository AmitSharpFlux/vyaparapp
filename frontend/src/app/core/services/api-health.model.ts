export interface DependencyHealth {
  status: string;
  description: string | null;
}

export interface ApiHealth {
  service: string;
  status: string;
  checkedAtUtc: string;
  dependencies: Record<string, DependencyHealth>;
}
