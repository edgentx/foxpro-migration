{{/*
  The release deployed today was created with `kubectl apply` under the plain
  name `foxpro-demo`, and the Deployment's selector and the Service's clusterIP
  are both IMMUTABLE fields. So the chart renders that exact name rather than
  the usual `<release>-<chart>` form: a rename here is not a cosmetic change,
  it is a delete-and-recreate of a live host.
*/}}
{{- define "foxpro.name" -}}
{{- default "foxpro-demo" .Values.fullnameOverride -}}
{{- end -}}

{{- define "foxpro.labels" -}}
app.kubernetes.io/name: {{ include "foxpro.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
app.kubernetes.io/version: {{ .Chart.AppVersion | quote }}
helm.sh/chart: {{ .Chart.Name }}-{{ .Chart.Version }}
{{- end -}}

{{/*
  Selector labels are pinned to the single label the live Deployment was created
  with. spec.selector.matchLabels cannot be changed on an existing Deployment,
  so this must stay exactly `app: foxpro-demo` for the upgrade to be an upgrade.
*/}}
{{- define "foxpro.selectorLabels" -}}
app: {{ include "foxpro.name" . }}
{{- end -}}

{{/*
  Digest-pinned by default. microk8s caches by tag, so deploying by tag can
  silently roll a stale image (vforce360 has been bitten by exactly that); the
  deploy workflow resolves the digest it just pushed and sets image.digest.
*/}}
{{- define "foxpro.image" -}}
{{- if .Values.image.digest -}}
{{ .Values.image.registry }}/{{ .Values.image.repository }}@{{ .Values.image.digest }}
{{- else -}}
{{ .Values.image.registry }}/{{ .Values.image.repository }}:{{ .Values.image.tag }}
{{- end -}}
{{- end -}}
