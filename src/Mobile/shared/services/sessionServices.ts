import AsyncStorage from "@react-native-async-storage/async-storage";
import { AuthData, Status } from "../models/baseServiceModels";
import { BaseService } from "./baseService";
import { UserView } from "../models/commonModels";

const JWT_KEY = "jwt";
const REFRESH_TOKEN_KEY = "newToken";
const STATUS_KEY = "status";
const USER_DATA = "userView"

let refreshInFlight: Promise<boolean> | null = null;

export class SessionService {

  static async saveAuthDataAsync(authData: AuthData): Promise<void> {
    try {
      await AsyncStorage.setItem(JWT_KEY, authData.jwt);
      await AsyncStorage.setItem(REFRESH_TOKEN_KEY, authData.refreshToken);
      await AsyncStorage.setItem(USER_DATA, JSON.stringify(authData.userView))

      await this.saveStatusAsync(Status.loggedIn);
    } catch (error) {
      console.error("Erro ao salvar dados de autenticação", error);
    }
  }

  static async saveUserAsync(user: UserView): Promise<void> {
    try {
      await AsyncStorage.setItem("userData", JSON.stringify(user));
    } catch (error) {
      console.error("Erro ao salvar dados do usuário", error);
    }
  }

  static async saveStatusAsync(status: Status): Promise<void> {
    try {
      await AsyncStorage.setItem(STATUS_KEY, status.toString());
    } catch (error) {
      console.error("Erro ao salvar status", error);
    }
  }

  static async getJwtTokenAsync(): Promise<string | null> {
    try {
      return await AsyncStorage.getItem(JWT_KEY);
    } catch (error) {
      console.error("Erro ao buscar JWT token", error);
      return null;
    }
  }

  static async getStatusAsync(): Promise<string | null> {
    try {
      return await AsyncStorage.getItem(STATUS_KEY);
    } catch (error) {
      console.error("Erro ao buscar status", error);
      return null;
    }
  }

  static async clearSessionAsync(): Promise<void> {
    try {
      await AsyncStorage.removeItem(JWT_KEY);
      await AsyncStorage.removeItem(REFRESH_TOKEN_KEY);
      await AsyncStorage.removeItem(USER_DATA);
      await this.saveStatusAsync(Status.loggedOut);
    } catch (error) {
      console.error("Erro ao limpar sessão", error);
    }
  }

  // Chamadas que precisam renovar ao mesmo tempo esperam o mesmo refresh: o backend revoga o refresh token
  // a cada uso (rotação), e um segundo refresh com o token antigo derrubaria a sessão.
  static tryRefreshTokenAsync(): Promise<boolean> {
    refreshInFlight ??= SessionService.refreshTokenAsync().finally(() => { refreshInFlight = null; });
    return refreshInFlight;
  }

  private static async refreshTokenAsync(): Promise<boolean> {
    try {
      const userData = await AsyncStorage.getItem(USER_DATA);
      const refreshToken = await AsyncStorage.getItem(REFRESH_TOKEN_KEY);
      if (!userData || !refreshToken) {
        return false;
      }

      const user = JSON.parse(userData) as UserView;

      const response = await BaseService.PostAsync<AuthData, { userId: string; refreshToken: string }>(
        "/totem/RefreshToken/refresh", { userId: user.id, refreshToken }, false);

      if (!response.success) {
        return false;
      }

      await SessionService.saveAuthDataAsync(response.data);
      return true;
    } catch (error) {
      console.error("Falha ao renovar a sessão:", error);
      return false;
    }
  }

  static async getUserAsync(): Promise<UserView | null> {
    try {
      const jsonValue = await AsyncStorage.getItem(USER_DATA);
      let userViewConverted = jsonValue != null ? JSON.parse(jsonValue) as UserView : null;
      return userViewConverted;
    } catch (error) {
      console.error("Erro ao resgatar usuário - ", error);
      return null;
    }
  }
}