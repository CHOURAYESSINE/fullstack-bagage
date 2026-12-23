FROM node:24-alpine AS build
WORKDIR /app
COPY package*.json ./
RUN npm ci --no-audit --no-fund
COPY . .
RUN npx ng build agents
FROM nginxinc/nginx-unprivileged:stable-alpine
# Correctifs publiés depuis la création de l'image de base. Les modules inutilisés, liés à
# l'ancienne version de nginx, sont retirés pour permettre sa mise à jour depuis le dépôt Alpine.
USER root
RUN apk del $(apk info | grep '^nginx-module-') \
  && apk upgrade --no-cache \
  && apk add --no-cache 'nginx>=1.30.9'
USER 101
COPY agents/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist/agents/browser /usr/share/nginx/html
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=3s --start-period=10s CMD wget -q -O /dev/null http://127.0.0.1:8080/healthz || exit 1
