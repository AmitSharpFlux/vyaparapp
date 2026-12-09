# syntax=docker/dockerfile:1.7
# Angular PWA served by nginx. Build context: the repository root.
#   docker build -f frontend/Dockerfile -t vyapar-web .
FROM node:22-alpine AS build
WORKDIR /app
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY frontend/ ./
RUN npx ng build --configuration production

FROM nginx:1.29-alpine AS web
# Templates are rendered with environment variables (envsubst) when the container starts.
COPY frontend/docker/nginx.conf.template /etc/nginx/templates/default.conf.template
COPY --from=build /app/dist/vyapar-web/browser /usr/share/nginx/html
ENV MEDIA_ORIGIN="" \
    NGINX_ENVSUBST_FILTER="^MEDIA_ORIGIN$"
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=3s CMD wget -q -O /dev/null http://127.0.0.1:8080/healthz || exit 1
