# syntax=docker/dockerfile:1

FROM --platform=$BUILDPLATFORM node:26.13.1-slim AS eventcatalog-build
WORKDIR /eventcatalog
COPY package.json package-lock.json ./
RUN --mount=type=cache,target=/root/.npm npm ci --omit=dev
COPY . ./
RUN npm run build

FROM nginx:1.30.8-alpine AS eventcatalog
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=eventcatalog-build /eventcatalog/dist /usr/share/nginx/html
