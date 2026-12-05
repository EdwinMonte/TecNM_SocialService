# Etapa 1: Build de la SPA Vue 3 con pnpm
FROM node:22-alpine AS build
WORKDIR /app/frontend

RUN corepack enable && corepack prepare pnpm@11.22.0 --activate

COPY frontend/package.json frontend/pnpm-lock.yaml frontend/pnpm-workspace.yaml* ./
RUN pnpm install --frozen-lockfile

COPY frontend/ .
COPY backend/Modules/Expedients/social-service-documents.json /app/backend/Modules/Expedients/social-service-documents.json
ARG VITE_LOGIN_CONTROL_URL=""
ENV VITE_API_BASE_URL=/api \
    VITE_LOGIN_CONTROL_URL=${VITE_LOGIN_CONTROL_URL}
RUN pnpm run build

# Etapa 2: Servidor estático Nginx para producción con proxy hacia backend
FROM nginx:alpine AS runtime
COPY --from=build /app/frontend/dist /usr/share/nginx/html
COPY frontend/nginx.conf /etc/nginx/conf.d/default.conf

EXPOSE 443

HEALTHCHECK --interval=15s --timeout=5s --start-period=10s --retries=3 \
    CMD wget --quiet --no-check-certificate -O /dev/null https://127.0.0.1:443/health || exit 1

CMD ["nginx", "-g", "daemon off;"]
