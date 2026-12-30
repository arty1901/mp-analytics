# syntax=docker/dockerfile:1

FROM node:26.15.1-alpine AS build
WORKDIR /app
ENV NG_CLI_ANALYTICS=false

COPY web/package.json web/package-lock.json ./
RUN --mount=type=cache,target=/root/.npm \
    npm ci --no-audit --no-fund

COPY web/ ./
ARG ANGULAR_CONFIGURATION=production
RUN npm run build -- --configuration ${ANGULAR_CONFIGURATION}

FROM nginx:1.29-alpine AS runtime
COPY web/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist/mp-analytics-web/browser /usr/share/nginx/html
EXPOSE 8080
