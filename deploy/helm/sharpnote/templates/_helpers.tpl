{{- define "sharpnote.name" -}}
{{- default .Chart.Name .Values.nameOverride | trunc 63 | trimSuffix "-" }}
{{- end }}

{{- define "sharpnote.fullname" -}}
{{- default .Release.Name .Values.fullnameOverride | trunc 63 | trimSuffix "-" }}
{{- end }}

{{- define "sharpnote.labels" -}}
app.kubernetes.io/name: {{ include "sharpnote.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
{{- end }}

{{- define "sharpnote.selectorLabels" -}}
app.kubernetes.io/name: {{ include "sharpnote.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
{{- end }}
