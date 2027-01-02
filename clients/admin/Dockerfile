# syntax=docker/dockerfile:1.7

# Stage 1: build the SPA bundle
FROM node:26-alpine AS build
WORKDIR /app

# Install deps with a cached layer
COPY package.json package-lock.json ./
RUN npm ci

# Build
COPY . .
RUN npm run build

# Stage 2: serve via nginx
FROM nginx:1.31.8-alpine AS runtime
WORKDIR /usr/share/nginx/html

# Refresh Alpine security fixes and install only the runtime template tool.
RUN apk upgrade --no-cache && apk add --no-cache gettext-envsubst

# Replace the default nginx site
RUN rm -rf ./* /etc/nginx/conf.d/default.conf
COPY docker/nginx.conf /etc/nginx/conf.d/default.conf

# Copy the built bundle, the runtime config template (outside the web root so
# it is never served), and the entrypoint
COPY --from=build /app/dist/ ./
COPY docker/config.json.template /etc/fsh/config.json.template
COPY docker/docker-entrypoint.sh /docker-entrypoint.sh
RUN chmod +x /docker-entrypoint.sh \
    && sed -i -e '/^user /d' -e 's@^pid[[:space:]].*@pid /tmp/nginx.pid;@' /etc/nginx/nginx.conf \
    && touch config.json \
    && chown nginx:nginx config.json /var/cache/nginx

USER nginx
EXPOSE 80
ENTRYPOINT ["/docker-entrypoint.sh"]
